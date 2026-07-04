using Microsoft.Extensions.Logging;
using MiniRag.Core.Common;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Audit.Contracts;
using MiniRag.Core.Features.Audit.Models;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Requests;
using MiniRag.Core.Features.Projects.Contracts;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Security.Contracts;
using MiniRag.Core.Features.Tasks.Contracts;
using MiniRag.Core.Features.Tasks.Models;
using System.Security.Claims;
using System.Text.Json;

namespace MiniRag.Core.Features.Documents.Services;

public sealed class DocumentService
{
    private readonly IProjectRepository _projects;
    private readonly IAssetRepository _assets;
    private readonly IChunkRepository _chunks;
    private readonly IVectorDbProvider _vectorDb;
    private readonly INlpService _nlp;
    private readonly IDataService _dataService;
    private readonly IFileStorage _fileStorage;
    private readonly ITaskQueuePublisher _publisher;
    private readonly IResourceAuthorizer _authorizer;
    private readonly IAuditLogger _audit;
    private readonly ILogger<DocumentService> _logger;

    public DocumentService(IProjectRepository projects, IAssetRepository assets, IChunkRepository chunks,
        IVectorDbProvider vectorDb, INlpService nlp, IDataService dataService, IFileStorage fileStorage,
        ITaskQueuePublisher publisher, IResourceAuthorizer authorizer, IAuditLogger audit,
        ILogger<DocumentService> logger)
    {
        _projects = projects;
        _assets = assets;
        _chunks = chunks;
        _vectorDb = vectorDb;
        _nlp = nlp;
        _dataService = dataService;
        _fileStorage = fileStorage;
        _publisher = publisher;
        _authorizer = authorizer;
        _audit = audit;
        _logger = logger;
    }

    public async Task<Result> CreateAssetAsync(ClaimsPrincipal user, Guid projectUuid, Stream content,
        string fileName, string? contentType, long size, string? requiredPermission, CancellationToken ct)
    {
        await using var _ = content;

        var project = await _projects.GetProjectByUuidAsync(projectUuid, ct);
        if (project is null)
        {
            return ProjectNotFound();
        }
        if (!await _authorizer.CanAccessAsync(user, project, ct))
        {
            return AccessDenied();
        }

        var (isValid, signal) = _dataService.ValidateUploadedFile(new UploadValidationRequest
        {
            ContentType = contentType,
            SizeBytes = size,
        });
        if (!isValid)
        {
            return Result.Fail(ResultStatus.BadRequest, new { signal });
        }

        var (filePath, fileId) = _fileStorage.GenerateUniqueFilePath(fileName, project.ProjectId);

        try
        {
            await using var stream = File.Create(filePath);
            await content.CopyToAsync(stream, ct);
        }
        catch (Exception e)
        {
            _logger.LogError("Error while uploading file: {Message}", e.Message);
            return Result.Fail(ResultStatus.BadRequest, new { signal = ResponseSignal.FileUploadFailed });
        }

        var asset = new Asset
        {
            AssetProjectId = project.ProjectId,
            AssetType = AssetType.File,
            AssetName = fileId,
            AssetSize = (int)Math.Clamp(new FileInfo(filePath).Length, 0, int.MaxValue),
            OwnerUserId = project.OwnerUserId,
            RequiredPermission = string.IsNullOrWhiteSpace(requiredPermission) ? project.RequiredPermission : requiredPermission,
        };

        Asset record;
        try
        {
            record = await _assets.CreateAssetAsync(asset, ct);
        }
        catch (Exception e)
        {
            _logger.LogError("Error while recording uploaded asset: {Message}", e.Message);
            File.Delete(filePath);
            return Result.Fail(ResultStatus.BadRequest, new { signal = ResponseSignal.FileUploadFailed });
        }

        await AuditAsync(user, "asset.upload", "asset", record.AssetId.ToString(), ct);

        return Result.Ok(new
        {
            signal = ResponseSignal.FileUploadSuccess,
            file_id = record.AssetId.ToString(),
        });
    }

    public async Task<Result> ProcessAsync(ClaimsPrincipal user, Guid projectUuid, ProcessRequest request, CancellationToken ct)
    {
        var (denied, project) = await EnsureProcessAccessAsync(user, projectUuid, request.FileId, ct);
        if (denied is not null)
        {
            return denied;
        }

        var taskId = await _publisher.PublishAsync(new ProcessProjectFilesMessage
        {
            ProjectId = project!.ProjectId,
            FileId = request.FileId,
            ChunkSize = request.ChunkSize,
            OverlapSize = request.OverlapSize,
            DoReset = request.DoReset,
        }, ct);

        return Result.Ok(new { signal = ResponseSignal.ProcessingSuccess, task_id = taskId });
    }

    public async Task<Result> ProcessAndPushAsync(ClaimsPrincipal user, Guid projectUuid, ProcessRequest request, CancellationToken ct)
    {
        var (denied, project) = await EnsureProcessAccessAsync(user, projectUuid, request.FileId, ct);
        if (denied is not null)
        {
            return denied;
        }

        var taskId = await _publisher.PublishAsync(new ProcessAndPushWorkflowMessage
        {
            ProjectId = project!.ProjectId,
            FileId = request.FileId,
            ChunkSize = request.ChunkSize,
            OverlapSize = request.OverlapSize,
            DoReset = request.DoReset,
        }, ct);

        return Result.Ok(new { signal = ResponseSignal.ProcessAndPushWorkflowReady, workflow_task_id = taskId });
    }

    public async Task<Result> DeleteProjectAsync(ClaimsPrincipal user, Guid projectUuid, CancellationToken ct)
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

        var projectId = project.ProjectId;
        await _vectorDb.DeleteCollectionAsync(_nlp.CreateCollectionName(projectId), ct);
        await _chunks.DeleteChunksByProjectIdAsync(projectId, ct);
        await _assets.DeleteProjectAssetsAsync(projectId, ct);
        await _projects.DeleteProjectAsync(projectId, ct);
        _fileStorage.DeleteProjectFiles(projectId);

        await AuditAsync(user, "project.delete", "project", project.ProjectUuid.ToString(), ct);

        return Result.Ok(new { signal = ResponseSignal.ProjectDeleted, project_uuid = project.ProjectUuid });
    }

    public async Task<Result> DeleteAssetAsync(ClaimsPrincipal user, Guid projectUuid, int assetId, CancellationToken ct)
    {
        var project = await _projects.GetProjectByUuidAsync(projectUuid, ct);
        if (project is null)
        {
            return ProjectNotFound();
        }

        var asset = await _assets.GetAssetByIdAsync(assetId, ct);
        if (asset is null || asset.AssetProjectId != project.ProjectId)
        {
            return Result.Fail(ResultStatus.NotFound, new { signal = ResponseSignal.FileIdError });
        }

        if (!await _authorizer.CanAccessAsync(user, asset, ct))
        {
            return AccessDenied();
        }

        var projectId = project.ProjectId;
        var chunkIds = await _chunks.GetChunkIdsByAssetIdAsync(assetId, ct);
        await _vectorDb.DeleteByChunkIdsAsync(_nlp.CreateCollectionName(projectId), chunkIds, ct);
        await _chunks.DeleteChunksByAssetIdAsync(assetId, ct);
        await _assets.DeleteAssetAsync(assetId, ct);
        _fileStorage.DeleteFile(projectId, asset.AssetName);

        await AuditAsync(user, "asset.delete", "asset", assetId.ToString(), ct);

        return Result.Ok(new { signal = ResponseSignal.AssetDeleted, asset_id = assetId });
    }

    public async Task<Result> ListProjectsAsync(ClaimsPrincipal user, int page, int pageSize, CancellationToken ct)
    {
        var (projects, totalPages) = await _projects.GetAllProjectsAsync(page, pageSize, ct);

        var accessible = new List<object>();
        foreach (var project in projects)
        {
            if (await _authorizer.CanAccessAsync(user, project, ct))
            {
                accessible.Add(new
                {
                    project_id = project.ProjectId,
                    project_uuid = project.ProjectUuid,
                    required_permission = project.RequiredPermission,
                    created_at = project.CreatedAt,
                    updated_at = project.UpdatedAt,
                });
            }
        }

        return Result.Ok(new { projects = accessible, total_pages = totalPages, page });
    }

    public async Task<Result> IndexAsync(ClaimsPrincipal user, Guid projectUuid, PushRequest request, CancellationToken ct)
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

        var taskId = await _publisher.PublishAsync(new IndexDataContentMessage { ProjectId = project.ProjectId, DoReset = request.DoReset }, ct);
        return Result.Ok(new { signal = ResponseSignal.DataPushTaskReady, task_id = taskId });
    }

    public async Task<Result> GetInfoAsync(ClaimsPrincipal user, Guid projectUuid, CancellationToken ct)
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

        var collectionInfo = await _nlp.GetVectorDbCollectionInfoAsync(project, ct);
        return Result.Ok(new
        {
            signal = ResponseSignal.VectorDbCollectionRetrieved,
            collection_info = collectionInfo,
        });
    }

    public async Task<Result> ListAssetsAsync(ClaimsPrincipal user, Guid projectUuid, CancellationToken ct)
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

        var assets = await _assets.GetAllProjectAssetsAsync(project.ProjectId, AssetType.File, ct);
        var items = assets.Select(a => new
        {
            asset_id = a.AssetId,
            asset_uuid = a.AssetUuid,
            asset_name = a.AssetName,
            asset_type = a.AssetType,
            asset_size = a.AssetSize,
            required_permission = a.RequiredPermission,
            created_at = a.CreatedAt,
        }).ToList();

        return Result.Ok(new { project_uuid = project.ProjectUuid, assets = items });
    }

    public async Task<Result> ListChunksAsync(ClaimsPrincipal user, Guid projectUuid, int page, int pageSize, CancellationToken ct)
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

        var total = await _chunks.GetTotalChunksCountAsync(project.ProjectId, ct);
        var chunks = await _chunks.GetProjectChunksAsync(project.ProjectId, page, pageSize, ct);
        var totalPages = pageSize > 0 ? (int)Math.Ceiling(total / (double)pageSize) : 0;

        var items = chunks.Select(c => new
        {
            chunk_id = c.ChunkId,
            chunk_uuid = c.ChunkUuid,
            chunk_order = c.ChunkOrder,
            asset_id = c.ChunkAssetId,
            text = c.ChunkText,
            metadata = PublicMetadata(c.ChunkMetadata),
            created_at = c.CreatedAt,
        }).ToList();

        return Result.Ok(new
        {
            project_uuid = project.ProjectUuid,
            chunks = items,
            total,
            page,
            page_size = pageSize,
            total_pages = totalPages,
        });
    }

    private static readonly string[] InternalMetadataKeys = { ChunkMetadataKeys.Source };

    private static string? PublicMetadata(string? metadataJson)
    {
        if (string.IsNullOrEmpty(metadataJson))
        {
            return metadataJson;
        }

        try
        {
            using var doc = JsonDocument.Parse(metadataJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return metadataJson;
            }

            var kept = doc.RootElement.EnumerateObject().Where(p => !InternalMetadataKeys.Contains(p.Name)).ToDictionary(p => p.Name, p => p.Value.Clone());
            return JsonSerializer.Serialize(kept);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public async Task<Result> ResetChunksAsync(ClaimsPrincipal user, Guid projectUuid, CancellationToken ct)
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

        var projectId = project.ProjectId;
        await _vectorDb.DeleteCollectionAsync(_nlp.CreateCollectionName(projectId), ct);
        var deleted = await _chunks.DeleteChunksByProjectIdAsync(projectId, ct);

        await AuditAsync(user, "chunks.reset", "project", project.ProjectUuid.ToString(), ct);

        return Result.Ok(new { signal = ResponseSignal.ChunksReset, deleted });
    }

    private async Task<(Result? Denied, Project? Project)> EnsureProcessAccessAsync(ClaimsPrincipal user, Guid projectUuid, string? fileId, CancellationToken ct)
    {
        var project = await _projects.GetProjectByUuidAsync(projectUuid, ct);
        if (project is null)
        {
            return (ProjectNotFound(), null);
        }

        if (!string.IsNullOrEmpty(fileId))
        {
            var asset = await _assets.GetAssetRecordAsync(project.ProjectId, fileId, ct);
            if (asset is null)
            {
                return (Result.Fail(ResultStatus.NotFound, new { signal = ResponseSignal.FileIdError }), null);
            }

            return await _authorizer.CanAccessAsync(user, asset, ct) ? (null, project) : (AccessDenied(), null);
        }

        return await _authorizer.CanAccessAsync(user, project, ct) ? (null, project) : (AccessDenied(), null);
    }

    private Task AuditAsync(ClaimsPrincipal user, string action, string targetType, string targetId, CancellationToken ct) => _audit.LogAsync(new AuditEntry(action, targetType, targetId, user.FindFirst(ClaimTypes.NameIdentifier)?.Value, user.Identity?.Name), ct);

    private static Result AccessDenied() => Result.Fail(ResultStatus.Forbidden, new { signal = ResponseSignal.AccessDenied });

    private static Result ProjectNotFound() => Result.Fail(ResultStatus.NotFound, new { signal = ResponseSignal.ProjectNotFoundError });
}
