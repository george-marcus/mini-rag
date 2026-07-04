using MiniRag.Core.Features.Audit.Models;

namespace MiniRag.Core.Features.Audit.Contracts;

public interface IAuditLogger
{
    Task LogAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}
