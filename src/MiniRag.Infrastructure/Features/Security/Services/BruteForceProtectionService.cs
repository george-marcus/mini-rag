using Microsoft.Extensions.Logging;
using MiniRag.Core.Features.Security.Contracts;
using StackExchange.Redis;

namespace MiniRag.Infrastructure.Features.Security.Services;

public sealed class BruteForceProtectionService : IBruteForceProtectionService
{
    private readonly IConnectionMultiplexer _redis;
    private readonly ILogger<BruteForceProtectionService> _logger;

    private const int MaxFailedAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan AttemptWindow = TimeSpan.FromMinutes(15);
    private const string AttemptKeyPrefix = "bf:attempts:";
    private const string LockoutKeyPrefix = "bf:lockout:";

    public BruteForceProtectionService(IConnectionMultiplexer redis, ILogger<BruteForceProtectionService> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    private IDatabase Db => _redis.GetDatabase();

    public async Task<bool> IsLockedOutAsync(string identifier)
    {
        var locked = await Db.KeyExistsAsync(LockoutKeyPrefix + identifier);
        if (locked)
        {
            _logger.LogWarning("Login attempt blocked for locked out identifier: {Identifier}", MaskIdentifier(identifier));
        }

        return locked;
    }

    public Task<TimeSpan?> GetRemainingLockoutTimeAsync(string identifier) =>
        Db.KeyTimeToLiveAsync(LockoutKeyPrefix + identifier);

    public async Task RecordFailedAttemptAsync(string identifier)
    {
        var attemptKey = AttemptKeyPrefix + identifier;
        var count = await Db.StringIncrementAsync(attemptKey);

        if (count == 1)
        {
            await Db.KeyExpireAsync(attemptKey, AttemptWindow);
        }

        _logger.LogWarning("Failed login attempt {AttemptNumber} for identifier: {Identifier}",
            count, MaskIdentifier(identifier));

        if (count >= MaxFailedAttempts)
        {
            await Db.StringSetAsync(LockoutKeyPrefix + identifier, "1", LockoutDuration);
            await Db.KeyDeleteAsync(attemptKey);
            _logger.LogWarning("Identifier locked out due to too many failed attempts: {Identifier}", MaskIdentifier(identifier));
        }
    }

    public Task RecordSuccessfulAttemptAsync(string identifier) =>
        Db.KeyDeleteAsync(AttemptKeyPrefix + identifier);

    public async Task<int> GetRemainingAttemptsAsync(string identifier)
    {
        var value = await Db.StringGetAsync(AttemptKeyPrefix + identifier);
        var used = value.HasValue ? (int)value : 0;
        return Math.Max(0, MaxFailedAttempts - used);
    }

    private static string MaskIdentifier(string identifier)
    {
        if (string.IsNullOrEmpty(identifier))
        {
            return "[empty]";
        }

        if (identifier.Contains('@'))
        {
            var parts = identifier.Split('@');
            var localPart = parts[0];
            var domain = parts.Length > 1 ? parts[1] : "";
            var maskedLocal = localPart.Length <= 2
                ? "**"
                : localPart[..2] + new string('*', Math.Min(localPart.Length - 2, 5));
            return $"{maskedLocal}@{domain}";
        }

        if (identifier.Contains('.'))
        {
            var parts = identifier.Split('.');
            if (parts.Length == 4)
            {
                return $"{parts[0]}.{parts[1]}.{parts[2]}.*";
            }
        }

        return identifier.Length <= 4
            ? new string('*', identifier.Length)
            : identifier[..4] + new string('*', Math.Min(identifier.Length - 4, 5));
    }
}
