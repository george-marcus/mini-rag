using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Security.Models;

namespace MiniRag.Core.Features.Security.Contracts;

public interface IJwtTokenService
{
    string GenerateAccessToken(string userId, string userName, string? email, IEnumerable<string> roles);

    DateTimeOffset AccessTokenExpiry { get; }
}

public interface IRefreshTokenService
{
    Task<IssuedRefreshToken> GenerateAsync(string userId, string? ipAddress, CancellationToken cancellationToken = default);
    Task<RefreshToken?> GetActiveAsync(string token, CancellationToken cancellationToken = default);
    Task<IssuedRefreshToken?> RotateAsync(RefreshToken oldToken, string? ipAddress, CancellationToken cancellationToken = default);
    Task RevokeAsync(string token, string? ipAddress, string? reason = null, CancellationToken cancellationToken = default);
    Task RevokeAllForUserAsync(string userId, string? ipAddress, string reason, CancellationToken cancellationToken = default);
}
