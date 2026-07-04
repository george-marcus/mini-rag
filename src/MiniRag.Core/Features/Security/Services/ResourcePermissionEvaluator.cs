using System.Security.Claims;

namespace MiniRag.Core.Features.Security.Services;

public static class ResourcePermissionEvaluator
{
    public static bool HasAccess(ClaimsPrincipal user, string? requiredPermission, string? ownerUserId)
    {
        if (user.IsInRole(Permissions.AdminRole))
        {
            return true;
        }

        var owned = !string.IsNullOrEmpty(ownerUserId);
        if (owned && ownerUserId == user.GetUserId())
        {
            return true;
        }

        if (!string.IsNullOrEmpty(requiredPermission))
        {
            return user.HasClaim(Permissions.ClaimType, requiredPermission);
        }

        return !owned;
    }
}
