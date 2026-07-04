using Microsoft.Extensions.Logging;
using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Requests;
using MiniRag.Core.Features.Projects.Contracts;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Tasks.Contracts;
using MiniRag.Core.Features.Tasks.Exceptions;
using MiniRag.Core.Features.Tasks.Models;
using System.Text.Json;

namespace MiniRag.Core.Features.Tasks.Services;

public sealed class FileProcessingHandler
{
    private readonly IIdempotencyManager _idempotency;
    private readonly IProjectRepository _projects;
    private readonly IAssetRepository _assets;
    private readonly IChunkRepository _chunks;
    private readonly IProcessingService _processing;
    private readonly INlpService _nlp;
    private readonly IVectorDbProvider _vectorDb;
    private readonly ITaskResultStore _resultStore;
    private readonly AppSettings _settings;
    private readonly ILogger<FileProcessingHandler> _logger;

    public FileProcessingHandler(IIdempotencyManager idempotency, IProjectRepository projects,
        IAssetRepository assets, IChunkRepository chunks, IProcessingService processing, INlpService nlp,
        IVectorDbProvider vectorDb, ITaskResultStore resultStore, AppSettings settings,
        ILogger<FileProcessingHandler> logger)
    {
        _idempotency = idempotency;
        _projects = projects;
        _assets = assets;
        _chunks = chunks;
        _processing = processing;
        _nlp = nlp;
        _vectorDb = vectorDb;
        _resultStore = resultStore;
        _settings = settings;
        _logger = logger;
    }

    public async Task<IReadOnlyDictionary<string, object?>> ProcessAsync(ProcessProjectFilesMessage message,
        string taskId, CancellationToken cancellationToken)
    {
        var queueTaskId = Guid.TryParse(taskId, out var g) ? g : (Guid?)null;

        var taskArgs = new Dictionary<string, object?>
        {
            ["project_id"] = message.ProjectId,
            ["file_id"] = message.FileId,
            ["chunk_size"] = message.ChunkSize,
            ["overlap_size"] = message.OverlapSize,
            ["do_reset"] = message.DoReset,
        };

        var (shouldExecute, existing) = await _idempotency.ShouldExecuteTaskAsync(TaskNames.ProcessProjectFiles, taskArgs, queueTaskId, _settings.Tasks.TimeLimit, cancellationToken);

        if (!shouldExecute)
        {
            _logger.LogWarning("Can not handle the task | status: {Status}", existing?.Status);
            return DeserializeResult(existing?.Result);
        }

        TaskExecution taskRecord;
        if (existing is not null)
        {
            await _idempotency.UpdateTaskStatusAsync(existing.ExecutionId, "PENDING", cancellationToken: cancellationToken);
            taskRecord = existing;
        }
        else
        {
            taskRecord = await _idempotency.CreateTaskRecordAsync(TaskNames.ProcessProjectFiles, taskArgs, queueTaskId, cancellationToken);
        }

        await _idempotency.UpdateTaskStatusAsync(taskRecord.ExecutionId, "STARTED", cancellationToken: cancellationToken);
        await _resultStore.SetStatusAsync(taskId, "STARTED", cancellationToken: cancellationToken);

        try
        {
            var project = await _projects.GetProjectAsync(message.ProjectId, cancellationToken);
            if (project is null)
            {
                await FailAsync(taskRecord.ExecutionId, taskId, ResponseSignal.ProjectNotFoundError, cancellationToken);
                throw new NonRetryableTaskException($"Project not found: {message.ProjectId}");
            }

            var projectFiles = new Dictionary<int, string>();
            if (!string.IsNullOrEmpty(message.FileId))
            {
                var asset = await _assets.GetAssetRecordAsync(project.ProjectId, message.FileId, cancellationToken);
                if (asset is null)
                {
                    await FailAsync(taskRecord.ExecutionId, taskId, ResponseSignal.FileIdError, cancellationToken);
                    throw new NonRetryableTaskException($"No assets for file: {message.FileId}");
                }
                projectFiles[asset.AssetId] = asset.AssetName;
            }
            else
            {
                var files = await _assets.GetAllProjectAssetsAsync(project.ProjectId, AssetType.File, cancellationToken);
                foreach (var f in files)
                    projectFiles[f.AssetId] = f.AssetName;
            }

            if (projectFiles.Count == 0)
            {
                await FailAsync(taskRecord.ExecutionId, taskId, ResponseSignal.NoFilesError, cancellationToken);
                throw new NonRetryableTaskException($"No files found for project_id: {project.ProjectId}");
            }

            var noFiles = 0;
            var allChunkRecords = new List<DataChunk>();

            foreach (var (assetId, fileId) in projectFiles)
            {
                var fileContent = await _processing.GetFileContentAsync(
                    new FileContentRequest { ProjectId = message.ProjectId, FileId = fileId }, cancellationToken);
                if (fileContent is null)
                {
                    _logger.LogError("Error while processing file: {FileId}", fileId);
                    continue;
                }

                var fileChunks = _processing.ProcessFileContent(new ProcessContentRequest
                {
                    FileContent = fileContent,
                    FileId = fileId,
                    ChunkSize = message.ChunkSize,
                    OverlapSize = message.OverlapSize,
                });
                if (fileChunks.Count == 0)
                {
                    _logger.LogError("No chunks for file_id: {FileId}", fileId);
                }

                allChunkRecords.AddRange(fileChunks.Select((chunk, i) => new DataChunk
                {
                    ChunkText = chunk.PageContent,
                    ChunkMetadata = JsonSerializer.Serialize(chunk.Metadata),
                    ChunkOrder = i + 1,
                    ChunkProjectId = project.ProjectId,
                    ChunkAssetId = assetId,
                }));
                noFiles++;
            }

            int noRecords;
            if (message.DoReset == 1)
            {
                noRecords = await _chunks.ReplaceProjectChunksAsync(project.ProjectId, allChunkRecords, cancellationToken: cancellationToken);
                await _vectorDb.DeleteCollectionAsync(_nlp.CreateCollectionName(project.ProjectId), cancellationToken);
            }
            else
            {
                noRecords = await _chunks.InsertManyChunksAsync(allChunkRecords, cancellationToken: cancellationToken);
            }

            var result = new Dictionary<string, object?>
            {
                ["signal"] = ResponseSignal.ProcessingSuccess,
                ["inserted_chunks"] = noRecords,
                ["processed_files"] = noFiles,
                ["project_id"] = message.ProjectId,
                ["do_reset"] = message.DoReset,
            };

            await _idempotency.UpdateTaskStatusAsync(taskRecord.ExecutionId, "SUCCESS",
                new Dictionary<string, object?> { ["signal"] = ResponseSignal.ProcessingSuccess }, cancellationToken);
            await _resultStore.SetStatusAsync(taskId, "SUCCESS", result, cancellationToken);

            _logger.LogInformation("Processed {NoFiles} file(s), inserted {NoRecords} chunk(s)", noFiles, noRecords);
            return result;
        }
        catch (Exception e)
        {
            _logger.LogError("Task failed: {Message}", e.Message);
            await _resultStore.SetStatusAsync(taskId, "FAILURE", cancellationToken: cancellationToken);
            throw;
        }
    }

    private async Task FailAsync(int executionId, string taskId, string signal, CancellationToken cancellationToken)
    {
        await _idempotency.UpdateTaskStatusAsync(executionId, "FAILURE", new Dictionary<string, object?> { ["signal"] = signal }, cancellationToken);
        await _resultStore.SetStatusAsync(taskId, "FAILURE", new Dictionary<string, object?> { ["signal"] = signal }, cancellationToken);
    }

    private static IReadOnlyDictionary<string, object?> DeserializeResult(string? json)
    {
        if (string.IsNullOrEmpty(json))
            return new Dictionary<string, object?>();
        return JsonSerializer.Deserialize<Dictionary<string, object?>>(json) ?? new Dictionary<string, object?>();
    }
}
