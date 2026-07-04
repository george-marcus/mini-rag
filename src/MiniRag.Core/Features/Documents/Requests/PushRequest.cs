namespace MiniRag.Core.Features.Documents.Requests;

public sealed class PushRequest
{
    public int ProjectId { get; set; }
    public int DoReset { get; set; } = 0;
}
