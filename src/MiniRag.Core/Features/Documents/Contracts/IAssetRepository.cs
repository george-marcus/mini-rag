using MiniRag.Core.Domain.Entities;

namespace MiniRag.Core.Features.Documents.Contracts;

public interface IAssetRepository
{
    Task<Asset> CreateAssetAsync(Asset asset, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Asset>> GetAllProjectAssetsAsync(int assetProjectId, string assetType, CancellationToken cancellationToken = default);
    Task<Asset?> GetAssetRecordAsync(int assetProjectId, string assetName, CancellationToken cancellationToken = default);
    Task<Asset?> GetAssetByIdAsync(int assetId, CancellationToken cancellationToken = default);
    Task<bool> SetAssetPermissionAsync(int assetId, string? permission, CancellationToken cancellationToken = default);
    Task<int> DeleteAssetAsync(int assetId, CancellationToken cancellationToken = default);
    Task<int> DeleteProjectAssetsAsync(int projectId, CancellationToken cancellationToken = default);
}
