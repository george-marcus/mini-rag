namespace MiniRag.Core.Domain.Entities;

public class Asset
{
    public int AssetId { get; set; }
    public Guid AssetUuid { get; set; } = Guid.NewGuid();
    public string AssetType { get; set; } = default!;
    public string AssetName { get; set; } = default!;
    public int AssetSize { get; set; }
    public string? AssetConfig { get; set; }
    public string? OwnerUserId { get; set; }
    public string? RequiredPermission { get; set; }
    public int AssetProjectId { get; set; }
    public Project? Project { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public ICollection<DataChunk> Chunks { get; set; } = new List<DataChunk>();
}
