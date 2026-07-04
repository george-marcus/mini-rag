using Microsoft.EntityFrameworkCore;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Audit.Contracts;
using MiniRag.Core.Features.Audit.Models;
using MiniRag.Infrastructure.Persistence;
using System.Text.Json;

namespace MiniRag.Infrastructure.Features.Audit.Services;

public sealed class AuditLogger : IAuditLogger
{
    private readonly IDbContextFactory<MiniRagDbContext> _factory;

    public AuditLogger(IDbContextFactory<MiniRagDbContext> factory) => _factory = factory;

    public async Task LogAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        db.AuditLogs.Add(new AuditLog
        {
            Action = entry.Action,
            TargetType = entry.TargetType,
            TargetId = entry.TargetId,
            ActorUserId = entry.ActorUserId,
            ActorUserName = entry.ActorUserName,
            Details = entry.Details is null ? null : JsonSerializer.Serialize(entry.Details),
        });
        await db.SaveChangesAsync(cancellationToken);
    }
}
