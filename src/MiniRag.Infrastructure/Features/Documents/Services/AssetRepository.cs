using Microsoft.EntityFrameworkCore;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Infrastructure.Persistence;

namespace MiniRag.Infrastructure.Features.Documents.Services;

public sealed class AssetRepository : IAssetRepository
{
    private readonly IDbContextFactory<MiniRagDbContext> _factory;

    public AssetRepository(IDbContextFactory<MiniRagDbContext> factory) => _factory = factory;

    public async Task<Asset> CreateAssetAsync(Asset asset, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        db.Assets.Add(asset);
        await db.SaveChangesAsync(cancellationToken);
        return asset;
    }

    public async Task<IReadOnlyList<Asset>> GetAllProjectAssetsAsync(int assetProjectId, string assetType,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Assets
            .Where(a => a.AssetProjectId == assetProjectId && a.AssetType == assetType)
            .ToListAsync(cancellationToken);
    }

    public async Task<Asset?> GetAssetRecordAsync(int assetProjectId, string assetName, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Assets.FirstOrDefaultAsync(a => a.AssetProjectId == assetProjectId && a.AssetName == assetName, cancellationToken);
    }

    public async Task<Asset?> GetAssetByIdAsync(int assetId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Assets.FirstOrDefaultAsync(a => a.AssetId == assetId, cancellationToken);
    }

    public async Task<bool> SetAssetPermissionAsync(int assetId, string? permission, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var asset = await db.Assets.FirstOrDefaultAsync(a => a.AssetId == assetId, cancellationToken);
        if (asset is null)
        {
            return false;
        }

        asset.RequiredPermission = permission;
        asset.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<int> DeleteAssetAsync(int assetId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Assets.Where(a => a.AssetId == assetId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<int> DeleteProjectAssetsAsync(int projectId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Assets.Where(a => a.AssetProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
    }
}
