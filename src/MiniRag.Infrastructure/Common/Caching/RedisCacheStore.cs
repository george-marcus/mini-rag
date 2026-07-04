using MiniRag.Core.Features.Search.Contracts;
using StackExchange.Redis;

namespace MiniRag.Infrastructure.Common.Caching;

public sealed class RedisCacheStore : ICacheStore
{
    private readonly IConnectionMultiplexer _redis;

    public RedisCacheStore(IConnectionMultiplexer redis)
    {
        _redis = redis;
    }

    public async Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        var value = await _redis.GetDatabase().StringGetAsync(key);
        return value.HasValue ? (byte[]?)value : null;
    }

    public async Task<IReadOnlyList<byte[]?>> GetManyAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken = default)
    {
        if (keys.Count == 0)
        {
            return Array.Empty<byte[]?>();
        }

        var redisKeys = new RedisKey[keys.Count];
        for (var i = 0; i < keys.Count; i++)
        {
            redisKeys[i] = keys[i];
        }

        var values = await _redis.GetDatabase().StringGetAsync(redisKeys);
        var result = new byte[keys.Count][];
        for (var i = 0; i < values.Length; i++)
        {
            result[i] = values[i].HasValue ? (byte[])values[i]! : null!;
        }
        return result;
    }

    public async Task SetAsync(string key, byte[] value, TimeSpan? ttl, CancellationToken cancellationToken = default)
    {
        await _redis.GetDatabase().StringSetAsync(key, value, ttl);
    }

    public async Task SetManyAsync(IReadOnlyList<KeyValuePair<string, byte[]>> entries, TimeSpan? ttl, CancellationToken cancellationToken = default)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var db = _redis.GetDatabase();
        var batch = db.CreateBatch();
        var tasks = new List<Task>(entries.Count);
        foreach (var entry in entries)
        {
            tasks.Add(batch.StringSetAsync(entry.Key, entry.Value, ttl));
        }
        batch.Execute();
        await Task.WhenAll(tasks);
    }
}
