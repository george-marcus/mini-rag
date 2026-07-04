namespace MiniRag.Core.Features.Audit.Models;

public sealed record AuditEntry(
    string Action,
    string? TargetType = null,
    string? TargetId = null,
    string? ActorUserId = null,
    string? ActorUserName = null,
    IReadOnlyDictionary<string, object?>? Details = null);
