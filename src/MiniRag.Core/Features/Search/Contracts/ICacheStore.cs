namespace MiniRag.Core.Features.Search.Contracts;

public interface ICacheStore
{
    Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<byte[]?>> GetManyAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken = default);
    Task SetAsync(string key, byte[] value, TimeSpan? ttl, CancellationToken cancellationToken = default);
    Task SetManyAsync(IReadOnlyList<KeyValuePair<string, byte[]>> entries, TimeSpan? ttl, CancellationToken cancellationToken = default);
}
