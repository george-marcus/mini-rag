using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Domain.Models;

namespace MiniRag.Core.Features.Documents.Contracts;

public interface IChunkRepository
{
    Task<DataChunk> CreateChunkAsync(DataChunk chunk, CancellationToken cancellationToken = default);
    Task<DataChunk?> GetChunkAsync(int chunkId, CancellationToken cancellationToken = default);
    Task<int> InsertManyChunksAsync(IReadOnlyList<DataChunk> chunks, int batchSize = 100, CancellationToken cancellationToken = default);
    Task<int> ReplaceProjectChunksAsync(int projectId, IReadOnlyList<DataChunk> chunks, int batchSize = 100, CancellationToken cancellationToken = default);
    Task<int> DeleteChunksByProjectIdAsync(int projectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<int>> GetChunkIdsByAssetIdAsync(int assetId, CancellationToken cancellationToken = default);
    Task<int> DeleteChunksByAssetIdAsync(int assetId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<DataChunk>> GetProjectChunksAsync(int projectId, int pageNo = 1, int pageSize = 50, CancellationToken cancellationToken = default);
    Task<int> GetTotalChunksCountAsync(int projectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<int, ChunkAssetAccess>> GetAssetAccessByChunkIdsAsync(IReadOnlyList<int> chunkIds, CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<int, ChunkAssetInfo>> GetAssetInfoByChunkIdsAsync(IReadOnlyList<int> chunkIds, CancellationToken cancellationToken = default);
}
