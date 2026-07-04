using MiniRag.Core.Configuration;
using MiniRag.Core.Features.Tasks.Contracts;
using StackExchange.Redis;
using System.Text.Json;

namespace MiniRag.Infrastructure.Features.Tasks.Services;

public sealed class RedisTaskResultStore : ITaskResultStore
{
    private readonly IConnectionMultiplexer _redis;
    private readonly TimeSpan _expiry;

    public RedisTaskResultStore(IConnectionMultiplexer redis, AppSettings settings)
    {
        _redis = redis;
        _expiry = TimeSpan.FromSeconds(settings.Tasks.ResultExpiresSeconds);
    }

    private static string Key(string taskId) => $"minirag:task-status:{taskId}";

    public async Task SetStatusAsync(string taskId, string status, object? result = null,
        CancellationToken cancellationToken = default)
    {
        var db = _redis.GetDatabase();
        var payload = JsonSerializer.Serialize(new { status, result });
        await db.StringSetAsync(Key(taskId), payload, _expiry);
    }

    public async Task<string?> GetStatusAsync(string taskId, CancellationToken cancellationToken = default)
    {
        var db = _redis.GetDatabase();
        var value = await db.StringGetAsync(Key(taskId));
        return value.HasValue ? value.ToString() : null;
    }
}
