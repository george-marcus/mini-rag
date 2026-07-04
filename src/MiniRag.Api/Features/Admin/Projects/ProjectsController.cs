using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Admin.Requests;
using MiniRag.Core.Features.Audit.Contracts;
using MiniRag.Core.Features.Audit.Models;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Projects.Contracts;
using MiniRag.Core.Features.Security;
using MiniRag.Core.Features.Security.Requests;
using System.Security.Claims;

namespace MiniRag.Api.Features.Admin.Controllers;

[Authorize(Roles = Permissions.AdminRole)]
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin")]
public sealed class ProjectsController : ControllerBase
{
    private readonly IProjectRepository _projects;
    private readonly IAssetRepository _assets;
    private readonly IAuditLogger _audit;

    public ProjectsController(IProjectRepository projects, IAssetRepository assets, IAuditLogger audit)
    {
        _projects = projects;
        _assets = assets;
        _audit = audit;
    }

    private Task AuditAsync(string action, string targetType, string? targetId, IReadOnlyDictionary<string, object?>? details = null, CancellationToken ct = default) => _audit.LogAsync(new AuditEntry(action, targetType, targetId, User.FindFirstValue(ClaimTypes.NameIdentifier), User.Identity?.Name, details), ct);

    [HttpGet("projects")]
    public async Task<IActionResult> ListProjects([FromQuery] int page = 1, [FromQuery] int pageSize = 100, CancellationToken ct = default)
    {
        var (projects, totalPages) = await _projects.GetAllProjectsAsync(page, pageSize, ct);
        var items = projects.Select(p => new
        {
            project_uuid = p.ProjectUuid,
            owner_user_id = p.OwnerUserId,
            required_permission = p.RequiredPermission,
            created_at = p.CreatedAt,
            updated_at = p.UpdatedAt,
        }).ToList();

        return Ok(new { projects = items, total_pages = totalPages, page });
    }

    [HttpPost("projects")]
    public async Task<IActionResult> CreateProject([FromBody] CreateProjectRequest request, CancellationToken ct)
    {
        var project = await _projects.CreateProjectAsync(new Project
        {
            OwnerUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            RequiredPermission = NormalizePermission(request.RequiredPermission),
        }, ct);

        await AuditAsync("project.create", "project", project.ProjectUuid.ToString(), new Dictionary<string, object?> { ["permission"] = project.RequiredPermission }, ct);
        return Ok(new { project_uuid = project.ProjectUuid, required_permission = project.RequiredPermission, created_at = project.CreatedAt });
    }

    [HttpPut("projects/{projectUuid:guid}/permission")]
    public async Task<IActionResult> SetProjectPermission(Guid projectUuid,
        [FromBody] SetProjectPermissionRequest request, CancellationToken ct)
    {
        var project = await _projects.GetProjectByUuidAsync(projectUuid, ct);
        if (project is null)
        {
            return NotFound(new { signal = ResponseSignal.ProjectNotFoundError });
        }

        await _projects.SetProjectPermissionAsync(project.ProjectId, NormalizePermission(request.Permission), ct);

        await AuditAsync("project.permission.set", "project", projectUuid.ToString(), new Dictionary<string, object?> { ["permission"] = request.Permission }, ct);
        return Ok(new { project_uuid = projectUuid, required_permission = request.Permission });
    }

    [HttpPut("assets/{assetId:int}/permission")]
    public async Task<IActionResult> SetAssetPermission(int assetId, [FromBody] SetAssetPermissionRequest request, CancellationToken ct)
    {
        request.AssetId = assetId;

        var updated = await _assets.SetAssetPermissionAsync(request.AssetId, NormalizePermission(request.Permission), ct);
        if (!updated)
        {
            return NotFound(new { signal = ResponseSignal.FileIdError });
        }

        await AuditAsync("asset.permission.set", "asset", request.AssetId.ToString(), new Dictionary<string, object?> { ["permission"] = request.Permission }, ct);
        return Ok(new { asset_id = request.AssetId, required_permission = request.Permission });
    }

    private static string? NormalizePermission(string? permission) => string.IsNullOrWhiteSpace(permission) ? null : permission.Trim();
}
