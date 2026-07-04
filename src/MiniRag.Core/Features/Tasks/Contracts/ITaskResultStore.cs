namespace MiniRag.Core.Features.Tasks.Contracts;

public interface ITaskResultStore
{
    Task SetStatusAsync(string taskId, string status, object? result = null, CancellationToken cancellationToken = default);
    Task<string?> GetStatusAsync(string taskId, CancellationToken cancellationToken = default);
}
