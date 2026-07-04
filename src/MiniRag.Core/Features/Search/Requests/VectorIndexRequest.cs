using MiniRag.Core.Domain.Entities;

namespace MiniRag.Core.Features.Search.Requests;

public sealed class VectorIndexRequest
{
    public required Project Project { get; init; }
    public required IReadOnlyList<DataChunk> Chunks { get; init; }
    public required IReadOnlyList<int> ChunkIds { get; init; }
    public bool DoReset { get; init; }
}
