using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniRag.Api.Features.Documents.Requests;
using MiniRag.Api.Hosting;
using MiniRag.Core.Features.Documents.Requests;
using MiniRag.Core.Features.Documents.Services;
using MiniRag.Core.Features.Security;

namespace MiniRag.Api.Features.Documents.Controllers;

[Authorize(Roles = Permissions.AdminRole)]
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/data")]
public sealed class DataController : ControllerBase
{
    private readonly DocumentService _documents;

    public DataController(DocumentService documents) => _documents = documents;

    [HttpGet("projects")]
    public async Task<IActionResult> ListProjects([FromQuery] int page = 1, [FromQuery] int pageSize = 100, CancellationToken ct = default)
    {
        var result = await _documents.ListProjectsAsync(User, page, pageSize, ct);
        return result.ToActionResult();
    }

    [HttpGet("projects/{projectUuid:guid}/assets")]
    public async Task<IActionResult> ListAssets(Guid projectUuid, CancellationToken ct)
    {
        var result = await _documents.ListAssetsAsync(User, projectUuid, ct);
        return result.ToActionResult();
    }

    [HttpGet("projects/{projectUuid:guid}/chunks")]
    public async Task<IActionResult> ListChunks(Guid projectUuid, [FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default)
    {
        var result = await _documents.ListChunksAsync(User, projectUuid, page, pageSize, ct);
        return result.ToActionResult();
    }

    [HttpDelete("chunks/{projectUuid:guid}")]
    public async Task<IActionResult> ResetChunks(Guid projectUuid, CancellationToken ct)
    {
        var result = await _documents.ResetChunksAsync(User, projectUuid, ct);
        return result.ToActionResult();
    }

    [HttpPost("upload/{projectUuid:guid}")]
    public async Task<IActionResult> Upload([FromForm] UploadRequest request, Guid projectUuid, CancellationToken ct)
    {
        var file = request.File;
        var result = await _documents.CreateAssetAsync(User, projectUuid, file.OpenReadStream(), file.FileName, file.ContentType, file.Length, request.RequiredPermission, ct);
        return result.ToActionResult();
    }

    [HttpPost("process/{projectUuid:guid}")]
    public async Task<IActionResult> Process(Guid projectUuid, [FromBody] ProcessRequest request, CancellationToken ct)
    {
        var result = await _documents.ProcessAsync(User, projectUuid, request, ct);
        return result.ToActionResult();
    }

    [HttpPost("process-and-push/{projectUuid:guid}")]
    public async Task<IActionResult> ProcessAndPush(Guid projectUuid, [FromBody] ProcessRequest request, CancellationToken ct)
    {
        var result = await _documents.ProcessAndPushAsync(User, projectUuid, request, ct);
        return result.ToActionResult();
    }

    [HttpPost("index/push/{projectUuid:guid}")]
    public async Task<IActionResult> Push(Guid projectUuid, [FromBody] PushRequest request, CancellationToken ct)
    {
        var result = await _documents.IndexAsync(User, projectUuid, request, ct);
        return result.ToActionResult();
    }

    [HttpGet("index/info/{projectUuid:guid}")]
    public async Task<IActionResult> IndexInfo(Guid projectUuid, CancellationToken ct)
    {
        var result = await _documents.GetInfoAsync(User, projectUuid, ct);
        return result.ToActionResult();
    }

    [HttpDelete("project/{projectUuid:guid}")]
    public async Task<IActionResult> DeleteProject(Guid projectUuid, CancellationToken ct)
    {
        var result = await _documents.DeleteProjectAsync(User, projectUuid, ct);
        return result.ToActionResult();
    }

    [HttpDelete("asset/{projectUuid:guid}/{assetId:int}")]
    public async Task<IActionResult> DeleteAsset(Guid projectUuid, int assetId, CancellationToken ct)
    {
        var result = await _documents.DeleteAssetAsync(User, projectUuid, assetId, ct);
        return result.ToActionResult();
    }
}
