using MiniRag.Core.Domain.Entities;
using System.Security.Claims;

namespace MiniRag.Core.Features.Security.Contracts;

public interface IResourceAuthorizer
{
    Task<bool> CanAccessAsync(ClaimsPrincipal user, Project project, CancellationToken cancellationToken = default);
    Task<bool> CanAccessAsync(ClaimsPrincipal user, Asset asset, CancellationToken cancellationToken = default);
}
