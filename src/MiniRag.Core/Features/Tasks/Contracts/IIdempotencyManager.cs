using MiniRag.Core.Domain.Entities;

namespace MiniRag.Core.Features.Tasks.Contracts;

public interface IIdempotencyManager
{
    string CreateArgsHash(string taskName, IReadOnlyDictionary<string, object?> taskArgs);
    Task<TaskExecution> CreateTaskRecordAsync(string taskName, IReadOnlyDictionary<string, object?> taskArgs, Guid? queueTaskId = null, CancellationToken cancellationToken = default);
    Task UpdateTaskStatusAsync(int executionId, string status, IReadOnlyDictionary<string, object?>? result = null, CancellationToken cancellationToken = default);
    Task<TaskExecution?> GetExistingTaskAsync(string taskName, IReadOnlyDictionary<string, object?> taskArgs, Guid? queueTaskId, CancellationToken cancellationToken = default);
    Task<(bool ShouldExecute, TaskExecution? Existing)> ShouldExecuteTaskAsync(string taskName, IReadOnlyDictionary<string, object?> taskArgs, Guid? queueTaskId, int taskTimeLimit = 600, CancellationToken cancellationToken = default);
    Task<int> CleanupOldTasksAsync(int timeRetentionSeconds = 86400, CancellationToken cancellationToken = default);
}
