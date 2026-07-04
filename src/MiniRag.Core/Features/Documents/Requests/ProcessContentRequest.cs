using MiniRag.Core.Domain.Models;

namespace MiniRag.Core.Features.Documents.Requests;

public sealed class ProcessContentRequest
{
    public required IReadOnlyList<LoadedDocument> FileContent { get; init; }
    public required string FileId { get; init; }
    public int ChunkSize { get; init; } = 100;
    public int OverlapSize { get; init; } = 20;
}
