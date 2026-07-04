using Microsoft.Extensions.Logging;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Projects.Contracts;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Search.Requests;
using MiniRag.Core.Features.Search.Services;
using MiniRag.Core.Features.Tasks.Contracts;
using MiniRag.Core.Features.Tasks.Exceptions;
using MiniRag.Core.Features.Tasks.Models;

namespace MiniRag.Core.Features.Tasks.Services;

public sealed class DataIndexingHandler
{
    private readonly IProjectRepository _projects;
    private readonly IChunkRepository _chunks;
    private readonly INlpService _nlp;
    private readonly IVectorDbProvider _vectorDb;
    private readonly LlmClients _llmClients;
    private readonly ITaskResultStore _resultStore;
    private readonly ILogger<DataIndexingHandler> _logger;

    public DataIndexingHandler(IProjectRepository projects, IChunkRepository chunks, INlpService nlp,
        IVectorDbProvider vectorDb, LlmClients llmClients, ITaskResultStore resultStore,
        ILogger<DataIndexingHandler> logger)
    {
        _projects = projects;
        _chunks = chunks;
        _nlp = nlp;
        _vectorDb = vectorDb;
        _llmClients = llmClients;
        _resultStore = resultStore;
        _logger = logger;
    }

    public async Task<IReadOnlyDictionary<string, object?>> IndexAsync(IndexDataContentMessage message, string taskId, CancellationToken cancellationToken)
    {
        await _resultStore.SetStatusAsync(taskId, "STARTED", cancellationToken: cancellationToken);

        try
        {
            var project = await _projects.GetProjectAsync(message.ProjectId, cancellationToken);
            if (project is null)
            {
                throw new NonRetryableTaskException($"Project not found: {message.ProjectId}");
            }

            var collectionName = _nlp.CreateCollectionName(project.ProjectId);
            await _vectorDb.CreateCollectionAsync(collectionName, _llmClients.Embedding.EmbeddingSize ?? 0, doReset: message.DoReset != 0, cancellationToken);

            var totalChunks = await _chunks.GetTotalChunksCountAsync(project.ProjectId, cancellationToken);
            _logger.LogInformation("Vector indexing: {Total} chunks", totalChunks);

            var hasRecords = true;
            var pageNo = 1;
            var insertedItemsCount = 0;

            while (hasRecords)
            {
                var pageChunks = await _chunks.GetProjectChunksAsync(project.ProjectId, pageNo, cancellationToken: cancellationToken);
                if (pageChunks.Count > 0)
                {
                    pageNo++;
                }

                if (pageChunks.Count == 0)
                {
                    hasRecords = false;
                    break;
                }

                var chunkIds = pageChunks.Select(c => c.ChunkId).ToList();
                var inserted = await _nlp.IndexIntoVectorDbAsync(new VectorIndexRequest
                {
                    Project = project,
                    Chunks = pageChunks,
                    ChunkIds = chunkIds,
                }, cancellationToken);

                if (!inserted)
                {
                    await _resultStore.SetStatusAsync(taskId, "FAILURE", new Dictionary<string, object?> { ["signal"] = ResponseSignal.InsertIntoVectorDbError }, cancellationToken);
                    throw new InvalidOperationException($"can not insert into vectorDB | project_id: {message.ProjectId}");
                }

                insertedItemsCount += pageChunks.Count;
            }

            var result = new Dictionary<string, object?>
            {
                ["signal"] = ResponseSignal.InsertIntoVectorDbSuccess,
                ["inserted_items_count"] = insertedItemsCount,
            };

            await _resultStore.SetStatusAsync(taskId, "SUCCESS", result, cancellationToken);
            return result;
        }
        catch (Exception e)
        {
            _logger.LogError("Task failed: {Message}", e.Message);
            await _resultStore.SetStatusAsync(taskId, "FAILURE", cancellationToken: cancellationToken);
            throw;
        }
    }
}
