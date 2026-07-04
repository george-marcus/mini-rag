namespace MiniRag.Core.Features.Documents.Requests;

public sealed class FileContentRequest
{
    public required int ProjectId { get; init; }
    public required string FileId { get; init; }
}
