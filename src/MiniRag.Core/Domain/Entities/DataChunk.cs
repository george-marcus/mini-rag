namespace MiniRag.Core.Domain.Entities;

public class DataChunk
{
    public int ChunkId { get; set; }
    public Guid ChunkUuid { get; set; } = Guid.NewGuid();
    public string ChunkText { get; set; } = default!;
    public string? ChunkMetadata { get; set; }
    public int ChunkOrder { get; set; }
    public int ChunkProjectId { get; set; }
    public Project? Project { get; set; }
    public int ChunkAssetId { get; set; }
    public Asset? Asset { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}
