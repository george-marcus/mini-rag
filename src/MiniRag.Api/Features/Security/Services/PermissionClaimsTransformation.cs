using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using MiniRag.Core.Features.Security;
using System.Security.Claims;

namespace MiniRag.Api.Features.Security.Services;

public sealed class PermissionClaimsTransformation : IClaimsTransformation
{
    private const string SentinelClaimType = "minirag:permissions_expanded";

    private readonly RoleManager<IdentityRole> _roleManager;

    public PermissionClaimsTransformation(RoleManager<IdentityRole> roleManager) => _roleManager = roleManager;

    public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity is not ClaimsIdentity { IsAuthenticated: true } identity)
        {
            return principal;
        }

        if (principal.HasClaim(c => c.Type == SentinelClaimType))
        {
            return principal;
        }

        var clone = identity.Clone();
        clone.AddClaim(new Claim(SentinelClaimType, "true"));

        var roleNames = principal.FindAll(clone.RoleClaimType).Select(c => c.Value).Distinct(StringComparer.Ordinal);
        foreach (var roleName in roleNames)
        {
            var role = await _roleManager.FindByNameAsync(roleName);
            if (role is null)
            {
                continue;
            }

            var roleClaims = await _roleManager.GetClaimsAsync(role);
            foreach (var claim in roleClaims)
            {
                if (claim.Type != Permissions.ClaimType)
                {
                    continue;
                }
                if (!clone.HasClaim(Permissions.ClaimType, claim.Value))
                {
                    clone.AddClaim(new Claim(Permissions.ClaimType, claim.Value));
                }
            }
        }

        var others = principal.Identities.Where(i => !ReferenceEquals(i, identity));
        return new ClaimsPrincipal(new[] { clone }.Concat(others));
    }
}
