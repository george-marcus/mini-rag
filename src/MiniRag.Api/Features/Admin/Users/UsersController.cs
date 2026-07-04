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
public sealed class UsersController : ControllerBase
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IAuditLogger _audit;

    public UsersController(UserManager<IdentityUser> userManager, RoleManager<IdentityRole> roleManager, IAuditLogger audit)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _audit = audit;
    }

    private Task AuditAsync(string action, string targetType, string? targetId, IReadOnlyDictionary<string, object?>? details = null, CancellationToken ct = default) => _audit.LogAsync(new AuditEntry(action, targetType, targetId, User.FindFirstValue(ClaimTypes.NameIdentifier), User.Identity?.Name, details), ct);

    [HttpGet("users")]
    public async Task<IActionResult> GetUsers()
    {
        var users = _userManager.Users.OrderBy(u => u.UserName).ToList();
        var items = new List<object>(users.Count);
        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            items.Add(new { user_id = user.Id, username = user.UserName, roles });
        }

        return Ok(new { users = items });
    }

    [HttpPost("users/{userId}/roles")]
    public async Task<IActionResult> AssignRole(string userId, [FromBody] AssignRoleRequest request)
    {
        request.UserId = userId;

        if (string.IsNullOrWhiteSpace(request.Role))
        {
            return BadRequest(new { error = "role is required" });
        }

        var user = await _userManager.FindByIdAsync(request.UserId);
        if (user is null)
        {
            return NotFound(new { error = "user not found" });
        }

        if (!await _roleManager.RoleExistsAsync(request.Role))
        {
            return NotFound(new { error = "role not found" });
        }

        var result = await _userManager.AddToRoleAsync(user, request.Role);
        if (!result.Succeeded)
        {
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        await AuditAsync("user.role.assign", "user", request.UserId, new Dictionary<string, object?> { ["role"] = request.Role });
        return Ok(new { user_id = request.UserId, role = request.Role });
    }

    [HttpDelete("users/{userId}/roles/{role}")]
    public async Task<IActionResult> UnassignRole([FromRoute] UnassignRoleRequest request)
    {
        var user = await _userManager.FindByIdAsync(request.UserId);
        if (user is null)
        {
            return NotFound(new { error = "user not found" });
        }

        var result = await _userManager.RemoveFromRoleAsync(user, request.Role);
        if (!result.Succeeded)
        {
            return BadRequest(new { errors = result.Errors.Select(e => e.Description) });
        }

        await AuditAsync("user.role.unassign", "user", request.UserId, new Dictionary<string, object?> { ["role"] = request.Role });
        return Ok(new { user_id = request.UserId, role = request.Role });
    }
}
