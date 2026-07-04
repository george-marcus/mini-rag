using MiniRag.Core.Configuration;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Contracts;
using StackExchange.Redis;
using System.Text.Json;

namespace MiniRag.Infrastructure.Features.Search.Services;

public sealed class RedisConversationStore : IConversationStore
{
    private readonly IConnectionMultiplexer _redis;
    private readonly TimeSpan _expiry;

    public RedisConversationStore(IConnectionMultiplexer redis, AppSettings settings)
    {
        _redis = redis;
        _expiry = TimeSpan.FromSeconds(settings.Tasks.ConversationExpiresSeconds);
    }

    private static string Key(string ownerId, string conversationId) => $"minirag:conversation:{ownerId}:{conversationId}";

    public async Task<IReadOnlyList<ChatMessage>?> GetAsync(string ownerId, string conversationId, CancellationToken cancellationToken = default)
    {
        var db = _redis.GetDatabase();
        var value = await db.StringGetAsync(Key(ownerId, conversationId));
        return value.HasValue ? JsonSerializer.Deserialize<List<ChatMessage>>(value.ToString()) : null;
    }

    public async Task SaveAsync(string ownerId, string conversationId, IReadOnlyList<ChatMessage> history, CancellationToken cancellationToken = default)
    {
        var db = _redis.GetDatabase();
        var payload = JsonSerializer.Serialize(history);
        await db.StringSetAsync(Key(ownerId, conversationId), payload, _expiry);
    }
}
