using System.ComponentModel.DataAnnotations;

namespace MiniRag.Core.Features.Documents.Requests;

public sealed class ProcessRequest
{
    public int ProjectId { get; set; }
    public string? FileId { get; set; }
    [Range(1, 100_000)]
    public int ChunkSize { get; set; } = 100;
    [Range(0, 10_000)]
    public int OverlapSize { get; set; } = 20;
    [Range(0, 1)]
    public int DoReset { get; set; } = 0;
}
