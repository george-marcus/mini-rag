using Microsoft.AspNetCore.Authorization;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Security.Contracts;
using System.Security.Claims;

namespace MiniRag.Api.Features.Security.Services;

public sealed class ResourceAuthorizer : IResourceAuthorizer
{
    private readonly IAuthorizationService _authorization;

    public ResourceAuthorizer(IAuthorizationService authorization) => _authorization = authorization;

    public async Task<bool> CanAccessAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default) => (await _authorization.AuthorizeAsync(user, project, ResourceOperations.Access)).Succeeded;

    public async Task<bool> CanAccessAsync(ClaimsPrincipal user, Asset asset, CancellationToken cancellationToken = default) => (await _authorization.AuthorizeAsync(user, asset, ResourceOperations.Access)).Succeeded;
}
