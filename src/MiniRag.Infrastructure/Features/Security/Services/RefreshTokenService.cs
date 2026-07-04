using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using MiniRag.Core.Configuration;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Security.Contracts;
using MiniRag.Core.Features.Security.Models;
using MiniRag.Infrastructure.Persistence;
using System.Security.Cryptography;
using System.Text;

namespace MiniRag.Infrastructure.Features.Security.Services;

public sealed class RefreshTokenService : IRefreshTokenService
{
    private readonly IDbContextFactory<MiniRagDbContext> _factory;
    private readonly ILogger<RefreshTokenService> _logger;
    private readonly int _expiryDays;
    private readonly int _maxActiveTokensPerUser;

    public RefreshTokenService(
        IDbContextFactory<MiniRagDbContext> factory,
        AppSettings appSettings,
        ILogger<RefreshTokenService> logger)
    {
        _factory = factory;
        _logger = logger;
        _expiryDays = appSettings.Jwt.RefreshTokenDays;
        _maxActiveTokensPerUser = appSettings.Jwt.MaxActiveTokensPerUser;
    }

    public async Task<IssuedRefreshToken> GenerateAsync(string userId, string? ipAddress, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        await CleanupUserTokensAsync(db, userId, cancellationToken);

        var rawToken = GenerateSecureToken();
        var refreshToken = new RefreshToken
        {
            Token = HashToken(rawToken),
            UserId = userId,
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(_expiryDays),
            CreatedAt = DateTimeOffset.UtcNow,
            CreatedByIp = ipAddress,
        };

        db.RefreshTokens.Add(refreshToken);
        await db.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Generated new refresh token for user {UserId}", userId);
        return new IssuedRefreshToken(rawToken, refreshToken.ExpiresAt);
    }

    public async Task<RefreshToken?> GetActiveAsync(string token, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var tokenHash = HashToken(token);
        var refreshToken = await db.RefreshTokens.FirstOrDefaultAsync(x => x.Token == tokenHash, cancellationToken);

        if (refreshToken == null)
        {
            _logger.LogWarning("Refresh token not found");
            return null;
        }

        if (!refreshToken.IsActive)
        {
            _logger.LogWarning("Refresh token is not active for user {UserId}", refreshToken.UserId);

            if (refreshToken.IsRevoked)
            {
                await RevokeDescendantTokensAsync(db, refreshToken, "Attempted reuse of revoked token", cancellationToken);
            }

            return null;
        }

        return refreshToken;
    }

    public async Task<IssuedRefreshToken?> RotateAsync(RefreshToken oldToken, string? ipAddress, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);

        var claimed = await db.RefreshTokens
            .Where(x => x.Token == oldToken.Token && x.RevokedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow)
            .ExecuteUpdateAsync(s => s
                .SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow)
                .SetProperty(x => x.RevokedByIp, ipAddress)
                .SetProperty(x => x.RevokeReason, "Replaced by new token"), cancellationToken);

        if (claimed == 0)
        {
            _logger.LogWarning("Refresh token rotation lost a concurrent race for user {UserId}", oldToken.UserId);
            return null;
        }

        var issued = await GenerateAsync(oldToken.UserId, ipAddress, cancellationToken);

        await db.RefreshTokens
            .Where(x => x.Token == oldToken.Token)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.ReplacedByToken, HashToken(issued.Token)), cancellationToken);

        return issued;
    }

    public Task RevokeAsync(string token, string? ipAddress, string? reason = null, CancellationToken cancellationToken = default) =>
        RevokeByHashAsync(HashToken(token), ipAddress, reason, cancellationToken);

    private async Task RevokeByHashAsync(string tokenHash, string? ipAddress, string? reason, CancellationToken cancellationToken)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var refreshToken = await db.RefreshTokens.FirstOrDefaultAsync(x => x.Token == tokenHash, cancellationToken);
        if (refreshToken == null || refreshToken.IsRevoked)
        {
            return;
        }

        refreshToken.RevokedAt = DateTimeOffset.UtcNow;
        refreshToken.RevokedByIp = ipAddress;
        refreshToken.RevokeReason = reason;

        await db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Revoked refresh token for user {UserId}. Reason: {Reason}", refreshToken.UserId, reason);
    }

    public async Task RevokeAllForUserAsync(string userId, string? ipAddress, string reason, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var tokens = await db.RefreshTokens
            .Where(x => x.UserId == userId && x.RevokedAt == null)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
        {
            token.RevokedAt = DateTimeOffset.UtcNow;
            token.RevokedByIp = ipAddress;
            token.RevokeReason = reason;
        }

        await db.SaveChangesAsync(cancellationToken);
        _logger.LogInformation("Revoked all refresh tokens for user {UserId}. Reason: {Reason}", userId, reason);
    }

    private async Task RevokeDescendantTokensAsync(MiniRagDbContext db, RefreshToken token, string reason, CancellationToken cancellationToken)
    {
        var current = token;
        while (!string.IsNullOrEmpty(current.ReplacedByToken))
        {
            var next = await db.RefreshTokens.FirstOrDefaultAsync(x => x.Token == current.ReplacedByToken, cancellationToken);
            if (next == null)
            {
                break;
            }

            if (next.IsActive)
            {
                next.RevokedAt = DateTimeOffset.UtcNow;
                next.RevokeReason = reason;
            }

            current = next;
        }

        await db.SaveChangesAsync(cancellationToken);
        _logger.LogWarning("Revoked descendant tokens for user {UserId} due to potential token theft", token.UserId);
    }

    private async Task CleanupUserTokensAsync(MiniRagDbContext db, string userId, CancellationToken cancellationToken)
    {
        var expiredTokens = await db.RefreshTokens
            .Where(x => x.UserId == userId && x.ExpiresAt < DateTimeOffset.UtcNow)
            .ToListAsync(cancellationToken);

        db.RefreshTokens.RemoveRange(expiredTokens);

        var activeTokens = await db.RefreshTokens
            .Where(x => x.UserId == userId && x.RevokedAt == null && x.ExpiresAt >= DateTimeOffset.UtcNow)
            .OrderByDescending(x => x.CreatedAt)
            .ToListAsync(cancellationToken);

        if (activeTokens.Count >= _maxActiveTokensPerUser)
        {
            foreach (var token in activeTokens.Skip(_maxActiveTokensPerUser - 1))
            {
                token.RevokedAt = DateTimeOffset.UtcNow;
                token.RevokeReason = "Exceeded max active tokens";
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static string GenerateSecureToken()
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(randomBytes)
            .Replace("+", "-")
            .Replace("/", "_")
            .Replace("=", "");
    }

    private static string HashToken(string token)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToBase64String(hash);
    }
}
