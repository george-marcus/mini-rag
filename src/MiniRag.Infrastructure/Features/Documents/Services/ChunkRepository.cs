using Microsoft.EntityFrameworkCore;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Infrastructure.Persistence;
using System.Text.Json;

namespace MiniRag.Infrastructure.Features.Documents.Services;

public sealed class ChunkRepository : IChunkRepository
{
    private readonly IDbContextFactory<MiniRagDbContext> _factory;

    public ChunkRepository(IDbContextFactory<MiniRagDbContext> factory) => _factory = factory;

    public async Task<DataChunk> CreateChunkAsync(DataChunk chunk, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        db.Chunks.Add(chunk);
        await db.SaveChangesAsync(cancellationToken);
        return chunk;
    }

    public async Task<DataChunk?> GetChunkAsync(int chunkId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Chunks.FirstOrDefaultAsync(c => c.ChunkId == chunkId, cancellationToken);
    }

    public async Task<int> InsertManyChunksAsync(IReadOnlyList<DataChunk> chunks, int batchSize = 100,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        for (var i = 0; i < chunks.Count; i += batchSize)
        {
            var batch = chunks.Skip(i).Take(batchSize);
            db.Chunks.AddRange(batch);
        }
        await db.SaveChangesAsync(cancellationToken);
        return chunks.Count;
    }

    public async Task<int> ReplaceProjectChunksAsync(int projectId, IReadOnlyList<DataChunk> chunks, int batchSize = 100, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        await db.Chunks.Where(c => c.ChunkProjectId == projectId).ExecuteDeleteAsync(cancellationToken);

        for (var i = 0; i < chunks.Count; i += batchSize)
        {
            db.Chunks.AddRange(chunks.Skip(i).Take(batchSize));
        }
        await db.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);
        return chunks.Count;
    }

    public async Task<int> DeleteChunksByProjectIdAsync(int projectId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Chunks.Where(c => c.ChunkProjectId == projectId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<int>> GetChunkIdsByAssetIdAsync(int assetId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Chunks.Where(c => c.ChunkAssetId == assetId).Select(c => c.ChunkId).ToListAsync(cancellationToken);
    }

    public async Task<int> DeleteChunksByAssetIdAsync(int assetId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Chunks.Where(c => c.ChunkAssetId == assetId).ExecuteDeleteAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DataChunk>> GetProjectChunksAsync(int projectId, int pageNo = 1, int pageSize = 50, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Chunks
            .Where(c => c.ChunkProjectId == projectId)
            .OrderBy(c => c.ChunkId)
            .Skip((pageNo - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<int> GetTotalChunksCountAsync(int projectId, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.Chunks.CountAsync(c => c.ChunkProjectId == projectId, cancellationToken);
    }

    public async Task<IReadOnlyDictionary<int, ChunkAssetAccess>> GetAssetAccessByChunkIdsAsync(IReadOnlyList<int> chunkIds, CancellationToken cancellationToken = default)
    {
        if (chunkIds.Count == 0)
        {
            return new Dictionary<int, ChunkAssetAccess>();
        }

        var ids = chunkIds.Distinct().ToList();

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Chunks
            .Where(c => ids.Contains(c.ChunkId))
            .Join(db.Assets, c => c.ChunkAssetId, a => a.AssetId,
                (c, a) => new { c.ChunkId, a.RequiredPermission, a.OwnerUserId })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.ChunkId, r => new ChunkAssetAccess(r.RequiredPermission, r.OwnerUserId));
    }

    public async Task<IReadOnlyDictionary<int, ChunkAssetInfo>> GetAssetInfoByChunkIdsAsync(IReadOnlyList<int> chunkIds, CancellationToken cancellationToken = default)
    {
        if (chunkIds.Count == 0)
        {
            return new Dictionary<int, ChunkAssetInfo>();
        }

        var ids = chunkIds.Distinct().ToList();

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var rows = await db.Chunks
            .Where(c => ids.Contains(c.ChunkId))
            .Join(db.Assets, c => c.ChunkAssetId, a => a.AssetId,
                (c, a) => new { c.ChunkId, a.AssetId, a.AssetName, c.ChunkMetadata })
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(r => r.ChunkId, r => new ChunkAssetInfo(r.AssetId, r.AssetName, ParsePage(r.ChunkMetadata)));
    }

    private static int? ParsePage(string? metadataJson)
    {
        if (string.IsNullOrEmpty(metadataJson))
            return null;

        try
        {
            using var doc = JsonDocument.Parse(metadataJson);
            if (doc.RootElement.TryGetProperty(ChunkMetadataKeys.Page, out var page) && page.TryGetInt32(out var value))
                return value;
        }
        catch (JsonException)
        {
            // Empty
        }

        return null;
    }
}
