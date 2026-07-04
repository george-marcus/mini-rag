namespace MiniRag.Core.Domain.Entities;

public class TaskExecution
{
    public int ExecutionId { get; set; }
    public string TaskName { get; set; } = default!;
    public string TaskArgsHash { get; set; } = default!;
    public Guid? QueueTaskId { get; set; }
    public string Status { get; set; } = "PENDING";
    public string? TaskArgs { get; set; }
    public string? Result { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}
