using Microsoft.AspNetCore.Authorization;

namespace MiniRag.Api.Features.Security.Services;

public sealed class ResourceAccessRequirement : IAuthorizationRequirement;
public static class ResourceOperations
{
    public static readonly ResourceAccessRequirement Access = new();
}
