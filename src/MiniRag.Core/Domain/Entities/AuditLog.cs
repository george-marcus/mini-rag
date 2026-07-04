namespace MiniRag.Core.Domain.Entities;

public class AuditLog
{
    public long AuditId { get; set; }
    public string? ActorUserId { get; set; }
    public string? ActorUserName { get; set; }
    public string Action { get; set; } = default!;
    public string? TargetType { get; set; }
    public string? TargetId { get; set; }
    public string? Details { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
