using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Models;

namespace MiniRag.Core.Features.Search.Contracts;

public interface IVectorDbProvider
{
    int DefaultVectorSize { get; }
    Task ConnectAsync(CancellationToken cancellationToken = default);
    Task DisconnectAsync(CancellationToken cancellationToken = default);
    Task<bool> IsCollectionExistedAsync(string collectionName, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<string>> ListAllCollectionsAsync(CancellationToken cancellationToken = default);
    Task<object?> GetCollectionInfoAsync(string collectionName, CancellationToken cancellationToken = default);
    Task<bool> DeleteCollectionAsync(string collectionName, CancellationToken cancellationToken = default);
    Task<bool> CreateCollectionAsync(string collectionName, int embeddingSize, bool doReset = false, CancellationToken cancellationToken = default);
    Task<bool> InsertOneAsync(string collectionName, string text, IReadOnlyList<float> vector, IReadOnlyDictionary<string, object?>? metadata = null, string? recordId = null, CancellationToken cancellationToken = default);
    Task<bool> InsertManyAsync(string collectionName, IReadOnlyList<string> texts, IReadOnlyList<float[]> vectors, IReadOnlyList<string?>? metadata = null, IReadOnlyList<int>? recordIds = null, int batchSize = 50, CancellationToken cancellationToken = default);
    Task<bool> DeleteByChunkIdsAsync(string collectionName, IReadOnlyList<int> chunkIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RetrievedDocument>?> SearchByVectorAsync(string collectionName, IReadOnlyList<float> vector, int limit, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RetrievedDocument>?> SearchHybridAsync(string collectionName, IReadOnlyList<float> vector, string queryText, int limit, CancellationToken cancellationToken = default);
}

public interface IVectorDbProviderFactory
{
    IVectorDbProvider? Create(VectorDbProvider provider);
}
