namespace MiniRag.Core.Features.Documents.Requests;

public sealed class UploadValidationRequest
{
    public string? ContentType { get; init; }
    public long SizeBytes { get; init; }
}
