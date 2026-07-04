using MiniRag.Core.Common;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Projects.Contracts;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Search.Models;
using MiniRag.Core.Features.Search.Requests;
using MiniRag.Core.Features.Security.Contracts;
using MiniRag.Core.Features.Security.Services;
using System.Runtime.CompilerServices;
using System.Security.Claims;

namespace MiniRag.Core.Features.Search.Services;

public sealed class NlpQueryService
{
    private readonly IProjectRepository _projects;
    private readonly IChunkRepository _chunks;
    private readonly INlpService _nlp;
    private readonly IResourceAuthorizer _authorizer;
    private readonly IConversationStore _conversations;

    public NlpQueryService(IProjectRepository projects, IChunkRepository chunks, INlpService nlp,
        IResourceAuthorizer authorizer, IConversationStore conversations)
    {
        _projects = projects;
        _chunks = chunks;
        _nlp = nlp;
        _authorizer = authorizer;
        _conversations = conversations;
    }

    public async Task<Result> SearchAsync(ClaimsPrincipal user, Guid projectUuid, SearchRequest request, CancellationToken ct)
    {
        var project = await _projects.GetProjectByUuidAsync(projectUuid, ct);
        if (project is null)
        {
            return ProjectNotFound();
        }
        if (!await _authorizer.CanAccessAsync(user, project, ct))
        {
            return AccessDenied();
        }

        var results = await _nlp.SearchVectorDbCollectionAsync(new VectorSearchRequest
        {
            Project = project,
            Text = request.Text,
            Limit = request.Limit,
            ResultFilter = BuildAssetPermissionFilter(user),
        }, ct);

        if (results is null || results.Count == 0)
        {
            return Result.Fail(ResultStatus.BadRequest, new { signal = ResponseSignal.VectorDbSearchError });
        }

        var sources = await ResolveSourcesAsync(results, ct);

        return Result.Ok(new
        {
            signal = ResponseSignal.VectorDbSearchSuccess,
            results = results.Select(r => new
            {
                text = r.Text,
                score = r.Score,
                chunk_id = r.ChunkId,
                source = Source(sources, r.ChunkId),
            }),
        });
    }

    public async Task<Result> AnswerAsync(ClaimsPrincipal user, Guid projectUuid, ChatRequest request, CancellationToken ct)
    {
        var project = await _projects.GetProjectByUuidAsync(projectUuid, ct);
        if (project is null)
        {
            return ProjectNotFound();
        }
        if (!await _authorizer.CanAccessAsync(user, project, ct))
        {
            return AccessDenied();
        }

        var ownerId = OwnerId(user);
        var conversationId = ConversationId(request.ConversationId);

        var history = await _conversations.GetAsync(ownerId, conversationId, ct);
        var (answer, _, updatedHistory, retrieved) = await _nlp.AnswerRagQuestionAsync(new RagQuestionRequest
        {
            Project = project,
            Query = request.Text,
            History = history,
            Limit = request.Limit,
            ResultFilter = BuildAssetPermissionFilter(user),
        }, ct);

        if (answer is null)
        {
            return Result.Fail(ResultStatus.BadRequest, new { signal = ResponseSignal.RagAnswerError });
        }

        if (updatedHistory is not null)
        {
            await _conversations.SaveAsync(ownerId, conversationId, updatedHistory, ct);
        }

        var citations = await BuildCitationsAsync(retrieved, ct);

        return Result.Ok(new
        {
            signal = ResponseSignal.RagAnswerSuccess,
            answer,
            conversation_id = conversationId,
            citations,
        });
    }

    public async Task<StreamResult> StreamAnswerAsync(ClaimsPrincipal user, Guid projectUuid, ChatRequest request, CancellationToken ct)
    {
        var project = await _projects.GetProjectByUuidAsync(projectUuid, ct);
        if (project is null)
        {
            return new StreamResult(ProjectNotFound(), null);
        }
        if (!await _authorizer.CanAccessAsync(user, project, ct))
        {
            return new StreamResult(AccessDenied(), null);
        }

        var ownerId = OwnerId(user);
        var conversationId = ConversationId(request.ConversationId);
        var history = await _conversations.GetAsync(ownerId, conversationId, ct);

        return new StreamResult(null, IterateStreamAsync(user, project, request, ownerId, conversationId, history, ct));
    }

    private async IAsyncEnumerable<SseEvent> IterateStreamAsync(ClaimsPrincipal user, Project project, ChatRequest request,
        string ownerId, string conversationId, IReadOnlyList<ChatMessage>? history, [EnumeratorCancellation] CancellationToken ct)
    {
        await foreach (var chunk in _nlp.AnswerRagQuestionStreamAsync(new RagQuestionRequest
        {
            Project = project,
            Query = request.Text,
            History = history,
            Limit = request.Limit,
            ResultFilter = BuildAssetPermissionFilter(user),
        }, ct))
        {
            switch (chunk)
            {
                case RagAnswerToken token:
                    yield return new SseEvent("token", new { text = token.Text });
                    break;

                case RagAnswerCompleted { Answer: null }:
                    yield return new SseEvent("error", new { signal = ResponseSignal.RagAnswerError });
                    break;

                case RagAnswerCompleted completed:
                    if (completed.ChatHistory is not null)
                    {
                        await _conversations.SaveAsync(ownerId, conversationId, completed.ChatHistory, ct);
                    }
                    var citations = await BuildCitationsAsync(completed.Sources, ct);
                    yield return new SseEvent("done", new { conversation_id = conversationId, citations });
                    break;
            }
        }
    }

    private static string OwnerId(ClaimsPrincipal user) => user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.Identity?.Name ?? "anonymous";

    private static string ConversationId(string? conversationId) => string.IsNullOrWhiteSpace(conversationId) ? Guid.NewGuid().ToString("N") : conversationId;

    private static Result AccessDenied() => Result.Fail(ResultStatus.Forbidden, new { signal = ResponseSignal.AccessDenied });

    private static Result ProjectNotFound() => Result.Fail(ResultStatus.NotFound, new { signal = ResponseSignal.ProjectNotFoundError });

    private async Task<IReadOnlyDictionary<int, ChunkAssetInfo>> ResolveSourcesAsync(IReadOnlyList<RetrievedDocument> documents, CancellationToken ct)
    {
        var chunkIds = documents.Where(d => d.ChunkId.HasValue).Select(d => d.ChunkId!.Value).Distinct().ToList();
        if (chunkIds.Count == 0)
        {
            return new Dictionary<int, ChunkAssetInfo>();
        }
        return await _chunks.GetAssetInfoByChunkIdsAsync(chunkIds, ct);
    }

    private static object? Source(IReadOnlyDictionary<int, ChunkAssetInfo> sources, int? chunkId) =>
        chunkId is int id && sources.TryGetValue(id, out var info)
            ? new { asset_id = info.AssetId, name = info.AssetName, page = info.Page }
            : null;

    private async Task<IReadOnlyList<object>> BuildCitationsAsync(
        IReadOnlyList<RetrievedDocument>? documents, CancellationToken ct)
    {
        if (documents is null || documents.Count == 0)
        {
            return Array.Empty<object>();
        }

        var sources = await ResolveSourcesAsync(documents, ct);
        return documents.Select((d, i) => (object)new
        {
            document = i + 1,
            chunk_id = d.ChunkId,
            score = d.Score,
            source = Source(sources, d.ChunkId),
        }).ToList();
    }

    private RetrievedDocumentFilter BuildAssetPermissionFilter(ClaimsPrincipal user) => async (documents, ct) =>
    {
        var chunkIds = documents.Where(d => d.ChunkId.HasValue).Select(d => d.ChunkId!.Value).Distinct().ToList();
        if (chunkIds.Count == 0)
        {
            return Array.Empty<RetrievedDocument>();
        }

        var access = await _chunks.GetAssetAccessByChunkIdsAsync(chunkIds, ct);
        return documents.Where(d => d.ChunkId is int id && access.TryGetValue(id, out var a) && ResourcePermissionEvaluator.HasAccess(user, a.RequiredPermission, a.OwnerUserId)).ToList();
    };
}
