using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using MiniRag.Core.Features.Admin.Requests;
using MiniRag.Core.Features.Audit.Contracts;
using MiniRag.Core.Features.Audit.Models;
using MiniRag.Core.Features.Security;
using System.Security.Claims;

namespace MiniRag.Api.Features.Admin.Controllers;

[Authorize(Roles = Permissions.AdminRole)]
[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/admin")]
public sealed class PermissionsController : ControllerBase
{
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IAuditLogger _audit;

    public PermissionsController(RoleManager<IdentityRole> roleManager, IAuditLogger audit)
    {
        _roleManager = roleManager;
        _audit = audit;
    }

    private Task AuditAsync(string action, string targetType, string? targetId, IReadOnlyDictionary<string, object?>? details = null, CancellationToken ct = default) => _audit.LogAsync(new AuditEntry(action, targetType, targetId, User.FindFirstValue(ClaimTypes.NameIdentifier), User.Identity?.Name, details), ct);

    [HttpGet("permissions")]
    public IActionResult GetPermissionCatalog() => Ok(new { permissions = Permissions.All });

    [HttpGet("roles")]
    public IActionResult GetRoles()
    {
        var roles = _roleManager.Roles.Select(r => r.Name).ToList();
        return Ok(new { roles });
    }

    [HttpPost("roles")]
    public async Task<IActionResult> CreateRole([FromBody] CreateRoleRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Role))
            return BadRequest(new { error = "role is required" });

        if (await _roleManager.RoleExistsAsync(request.Role))
            return Ok(new { role = request.Role, created = false });

        var result = await _roleManager.CreateAsync(new IdentityRole(request.Role));
        if (!result.Succeeded)
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });

        await AuditAsync("role.create", "role", request.Role);
        return Ok(new { role = request.Role, created = true });
    }

    [HttpGet("roles/{role}/permissions")]
    public async Task<IActionResult> GetRolePermissions(string role)
    {
        var entity = await _roleManager.FindByNameAsync(role);
        if (entity is null)
            return NotFound(new { error = "role not found" });

        var permissions = (await _roleManager.GetClaimsAsync(entity))
            .Where(c => c.Type == Permissions.ClaimType)
            .Select(c => c.Value)
            .ToList();

        return Ok(new { role, permissions });
    }

    [HttpPost("roles/{role}/permissions")]
    public async Task<IActionResult> AddRolePermission(string role, [FromBody] RolePermissionRequest request)
    {
        request.Role = role;

        if (string.IsNullOrWhiteSpace(request.Permission))
        {
            return BadRequest(new { error = "permission is required" });
        }

        var entity = await _roleManager.FindByNameAsync(request.Role);
        if (entity is null)
        {
            return NotFound(new { error = "role not found" });
        }

        var existing = await _roleManager.GetClaimsAsync(entity);
        if (existing.Any(c => c.Type == Permissions.ClaimType && c.Value == request.Permission))
        {
            return Ok(new { role = request.Role, permission = request.Permission, added = false });
        }

        var result = await _roleManager.AddClaimAsync(entity, new Claim(Permissions.ClaimType, request.Permission));
        if (!result.Succeeded)
        {
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        await AuditAsync("role.permission.add", "role", request.Role, new Dictionary<string, object?> { ["permission"] = request.Permission });
        return Ok(new { role = request.Role, permission = request.Permission, added = true });
    }

    [HttpDelete("roles/{role}/permissions")]
    public async Task<IActionResult> RemoveRolePermission([FromRoute] RemoveRolePermissionRequest request,
        [FromQuery] string permission)
    {
        request.Permission = permission;

        if (string.IsNullOrWhiteSpace(request.Permission))
        {
            return BadRequest(new { error = "permission is required" });
        }

        var entity = await _roleManager.FindByNameAsync(request.Role);
        if (entity is null)
        {
            return NotFound(new { error = "role not found" });
        }

        var result = await _roleManager.RemoveClaimAsync(entity, new Claim(Permissions.ClaimType, request.Permission));
        if (!result.Succeeded)
        {
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        await AuditAsync("role.permission.remove", "role", request.Role, new Dictionary<string, object?> { ["permission"] = request.Permission });
        return Ok(new { role = request.Role, permission = request.Permission, removed = true });
    }
}
