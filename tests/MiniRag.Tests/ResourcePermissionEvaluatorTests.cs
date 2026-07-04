using MiniRag.Core.Features.Security;
using MiniRag.Core.Features.Security.Services;
using System.Security.Claims;
using Xunit;

namespace MiniRag.Tests;

public sealed class ResourcePermissionEvaluatorTests
{
    private static ClaimsPrincipal User(string userId, string? role = null, string? permission = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, userId) };
        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
        }
        if (permission is not null)
        {
            claims.Add(new Claim(Permissions.ClaimType, permission));
        }
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "Test"));
    }

    [Fact]
    public void Owner_CanAccessOwnedResource()
    {
        Assert.True(ResourcePermissionEvaluator.HasAccess(User("alice"), requiredPermission: null, ownerUserId: "alice"));
    }

    [Fact]
    public void NonOwner_WithoutPermission_IsDeniedOnOwnedResource()
    {
        Assert.False(ResourcePermissionEvaluator.HasAccess(User("bob"), requiredPermission: null, ownerUserId: "alice"));
    }

    [Fact]
    public void Admin_BypassesOwnershipAndPermission()
    {
        Assert.True(ResourcePermissionEvaluator.HasAccess(User("bob", role: Permissions.AdminRole), requiredPermission: null, ownerUserId: "alice"));
    }

    [Fact]
    public void PermissionHolder_CanAccessSharedOwnedResource()
    {
        var user = User("bob", permission: Permissions.DocumentRead);
        Assert.True(ResourcePermissionEvaluator.HasAccess(user, requiredPermission: Permissions.DocumentRead, ownerUserId: "alice"));
    }

    [Fact]
    public void NonOwner_WithoutRequiredPermissionClaim_IsDenied()
    {
        var user = User("bob", permission: "document.write");
        Assert.False(ResourcePermissionEvaluator.HasAccess(user, requiredPermission: Permissions.DocumentRead, ownerUserId: "alice"));
    }

}
