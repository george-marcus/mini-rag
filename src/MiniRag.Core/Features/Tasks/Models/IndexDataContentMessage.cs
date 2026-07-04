using MiniRag.Core.Features.Tasks.Contracts;

namespace MiniRag.Core.Features.Tasks.Models;

public sealed class IndexDataContentMessage : ITaskMessage
{
    public string TaskId { get; set; } = default!;
    public int ProjectId { get; set; }
    public int DoReset { get; set; }
}
