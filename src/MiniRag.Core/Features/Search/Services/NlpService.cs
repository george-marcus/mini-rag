using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Search.Models;
using MiniRag.Core.Features.Search.Requests;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace MiniRag.Core.Features.Search.Services;

public sealed class NlpService : INlpService
{
    private readonly IVectorDbProvider _vectorDb;
    private readonly ILlmProvider _generation;
    private readonly ILlmProvider _embedding;
    private readonly ITemplateParser _templates;
    private readonly IReranker _reranker;
    private readonly RetrievalSettings _retrieval;

    public NlpService(LlmClients clients, IVectorDbProvider vectorDb, ITemplateParser templates,
        IReranker reranker, RetrievalSettings retrieval)
    {
        _vectorDb = vectorDb;
        _generation = clients.Generation;
        _embedding = clients.Embedding;
        _templates = templates;
        _reranker = reranker;
        _retrieval = retrieval;
    }


    private int EmbeddingDimension() => _embedding.EmbeddingSize ?? _vectorDb.DefaultVectorSize;

    public string CreateCollectionName(int projectId) => $"collection_{EmbeddingDimension()}_{projectId}".Trim();
    public async Task<bool> ResetVectorDbCollectionAsync(Project project, CancellationToken cancellationToken = default)
    {
        var collectionName = CreateCollectionName(project.ProjectId);
        return await _vectorDb.DeleteCollectionAsync(collectionName, cancellationToken);
    }

    public async Task<object?> GetVectorDbCollectionInfoAsync(Project project, CancellationToken cancellationToken = default)
    {
        var collectionName = CreateCollectionName(project.ProjectId);
        var info = await _vectorDb.GetCollectionInfoAsync(collectionName, cancellationToken);
        if (info is null)
        {
            return null;
        }
        var json = JsonSerializer.Serialize(info);
        return JsonSerializer.Deserialize<JsonElement>(json);
    }

    public async Task<bool> IndexIntoVectorDbAsync(VectorIndexRequest request, CancellationToken cancellationToken = default)
    {
        var embeddingSize = EmbeddingDimension();
        if (embeddingSize <= 0)
        {
            return false;
        }

        var collectionName = CreateCollectionName(request.Project.ProjectId);

        var texts = request.Chunks.Select(c => c.ChunkText).ToList();
        var metadata = request.Chunks.Select(c => c.ChunkMetadata).ToList();
        var vectors = await _embedding.EmbedTextAsync(texts, DocumentType.Document, cancellationToken);

        if (vectors is null)
        {
            return false;
        }

        if (vectors.Any(v => v.Length != embeddingSize))
        {
            return false;
        }

        await _vectorDb.CreateCollectionAsync(collectionName, embeddingSize, request.DoReset, cancellationToken);
        await _vectorDb.InsertManyAsync(collectionName, texts, vectors.ToList(), metadata, request.ChunkIds.ToList(), cancellationToken: cancellationToken);

        return true;
    }

    public async Task<IReadOnlyList<RetrievedDocument>?> SearchVectorDbCollectionAsync(VectorSearchRequest request, CancellationToken cancellationToken = default)
    {
        var collectionName = CreateCollectionName(request.Project.ProjectId);

        var vectors = await _embedding.EmbedTextAsync(new[] { request.Text }, DocumentType.Query, cancellationToken);
        if (vectors is null || vectors.Count == 0)
        {
            return null;
        }

        var queryVector = vectors[0];
        if (queryVector is null || queryVector.Length == 0)
        {
            return null;
        }

        var fetchLimit = _retrieval.EnableReranking ? Math.Max(request.Limit, request.Limit * _retrieval.RerankCandidateMultiplier) : request.Limit;

        var results = await _vectorDb.SearchHybridAsync(collectionName, queryVector, request.Text, fetchLimit, cancellationToken);
        if (results is null || results.Count == 0)
        {
            return null;
        }

        if (request.ResultFilter is not null)
        {
            results = await request.ResultFilter(results, cancellationToken);
            if (results.Count == 0)
            {
                return null;
            }
        }

        if (_retrieval.EnableReranking && results.Count > request.Limit)
        {
            results = _reranker.Rerank(request.Text, results, request.Limit);
        }

        return results;
    }

    public async Task<RagAnswer> AnswerRagQuestionAsync(RagQuestionRequest request, CancellationToken cancellationToken = default)
    {
        var query = request.Query;
        var history = request.History;

        var retrieved = await SearchVectorDbCollectionAsync(new VectorSearchRequest
        {
            Project = request.Project,
            Text = query,
            Limit = request.Limit,
            ResultFilter = request.ResultFilter,
        }, cancellationToken);
        if (retrieved is null || retrieved.Count == 0)
        {
            return new RagAnswer(null, null, null);
        }

        var (chatHistory, fullPrompt) = BuildRagInput(query, retrieved, history);

        var answer = await _generation.GenerateTextAsync(fullPrompt, chatHistory, cancellationToken: cancellationToken);
        if (answer is null)
        {
            return new RagAnswer(null, fullPrompt, null, retrieved);
        }

        return new RagAnswer(answer, fullPrompt, BuildUpdatedHistory(history, query, answer), retrieved);
    }

    public async IAsyncEnumerable<RagStreamChunk> AnswerRagQuestionStreamAsync(RagQuestionRequest request, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var query = request.Query;
        var history = request.History;

        var retrieved = await SearchVectorDbCollectionAsync(new VectorSearchRequest
        {
            Project = request.Project,
            Text = query,
            Limit = request.Limit,
            ResultFilter = request.ResultFilter,
        }, cancellationToken);
        if (retrieved is null || retrieved.Count == 0)
        {
            yield return new RagAnswerCompleted(null, null, null);
            yield break;
        }

        var (chatHistory, fullPrompt) = BuildRagInput(query, retrieved, history);

        var builder = new System.Text.StringBuilder();
        await foreach (var token in _generation.GenerateTextStreamAsync(fullPrompt, chatHistory, cancellationToken: cancellationToken))
        {
            builder.Append(token);
            yield return new RagAnswerToken(token);
        }

        var answer = builder.Length == 0 ? null : builder.ToString();
        var updatedHistory = answer is null ? null : BuildUpdatedHistory(history, query, answer);
        yield return new RagAnswerCompleted(answer, updatedHistory, retrieved);
    }

    private (List<ChatMessage> ChatHistory, string FullPrompt) BuildRagInput(string query,
        IReadOnlyList<RetrievedDocument> retrieved, IReadOnlyList<ChatMessage>? history)
    {
        var systemPrompt = _templates.Get("rag", "system_prompt");
        var documentsPrompts = string.Join("\n", retrieved.Select((doc, idx) =>
            _templates.Get("rag", "document_prompt", new Dictionary<string, object?>
            {
                ["doc_num"] = idx + 1,
                ["chunk_text"] = _generation.ProcessText(doc.Text),
            })));
        var footerPrompt = _templates.Get("rag", "footer_prompt", new Dictionary<string, object?>
        {
            ["query"] = query,
        });

        var chatHistory = new List<ChatMessage>
        {
            _generation.ConstructPrompt(systemPrompt ?? string.Empty, _generation.SystemRole),
        };

        if (history is not null)
        {
            foreach (var turn in history)
            {
                var role = turn.Role == _generation.AssistantRole ? _generation.AssistantRole : _generation.UserRole;
                chatHistory.Add(_generation.ConstructPrompt(turn.Content, role));
            }
        }

        var fullPrompt = string.Join("\n\n", documentsPrompts, footerPrompt);
        return (chatHistory, fullPrompt);
    }

    private List<ChatMessage> BuildUpdatedHistory(IReadOnlyList<ChatMessage>? history, string query, string answer) =>
        new(history ?? Array.Empty<ChatMessage>())
        {
            _generation.ConstructPrompt(query, _generation.UserRole),
            _generation.ConstructPrompt(answer, _generation.AssistantRole),
        };
}
