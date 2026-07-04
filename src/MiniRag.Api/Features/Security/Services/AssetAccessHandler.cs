using Microsoft.AspNetCore.Authorization;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Security.Services;

namespace MiniRag.Api.Features.Security.Services;

public sealed class AssetAccessHandler : AuthorizationHandler<ResourceAccessRequirement, Asset>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ResourceAccessRequirement requirement, Asset resource)
    {
        if (ResourcePermissionEvaluator.HasAccess(context.User, resource.RequiredPermission, resource.OwnerUserId))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
