namespace MiniRag.Api.Features.Documents.Requests;

public sealed class UploadRequest
{
    public int ProjectId { get; set; }
    public IFormFile File { get; set; } = default!;
    public string? RequiredPermission { get; set; }
}
