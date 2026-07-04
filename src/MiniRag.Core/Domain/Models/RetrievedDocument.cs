namespace MiniRag.Core.Domain.Models;

public sealed record RetrievedDocument
{
    public required string Text { get; init; }
    public required double Score { get; init; }
    public int? ChunkId { get; init; }
}
