namespace MiniRag.Core.Domain.Entities;

public class Project
{
    public int ProjectId { get; set; }
    public Guid ProjectUuid { get; set; } = Guid.NewGuid();
    public string? OwnerUserId { get; set; }
    public string? RequiredPermission { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
    public ICollection<DataChunk> Chunks { get; set; } = new List<DataChunk>();
    public ICollection<Asset> Assets { get; set; } = new List<Asset>();
}
