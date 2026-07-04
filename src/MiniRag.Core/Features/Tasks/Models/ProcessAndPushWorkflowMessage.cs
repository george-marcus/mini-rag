using MiniRag.Core.Features.Tasks.Contracts;

namespace MiniRag.Core.Features.Tasks.Models;

public sealed class ProcessAndPushWorkflowMessage : ITaskMessage
{
    public string TaskId { get; set; } = default!;
    public int ProjectId { get; set; }
    public string? FileId { get; set; }
    public int ChunkSize { get; set; }
    public int OverlapSize { get; set; }
    public int DoReset { get; set; }
}
