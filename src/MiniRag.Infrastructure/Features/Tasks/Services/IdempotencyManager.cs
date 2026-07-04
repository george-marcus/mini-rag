using Microsoft.EntityFrameworkCore;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Tasks.Contracts;
using MiniRag.Infrastructure.Persistence;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiniRag.Infrastructure.Features.Tasks.Services;

public sealed class IdempotencyManager : IIdempotencyManager
{
    private readonly IDbContextFactory<MiniRagDbContext> _factory;

    public IdempotencyManager(IDbContextFactory<MiniRagDbContext> factory) => _factory = factory;

    public string CreateArgsHash(string taskName, IReadOnlyDictionary<string, object?> taskArgs)
    {
        var combined = new SortedDictionary<string, object?>(StringComparer.Ordinal);
        foreach (var kv in taskArgs)
        {
            combined[kv.Key] = kv.Value;
        }
        combined["task_name"] = taskName;

        var json = JsonSerializer.Serialize(combined);
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(json));
        return Convert.ToHexStringLower(bytes);
    }

    public async Task<TaskExecution> CreateTaskRecordAsync(string taskName,
        IReadOnlyDictionary<string, object?> taskArgs, Guid? queueTaskId = null,
        CancellationToken cancellationToken = default)
    {
        var record = new TaskExecution
        {
            TaskName = taskName,
            TaskArgsHash = CreateArgsHash(taskName, taskArgs),
            TaskArgs = JsonSerializer.Serialize(taskArgs),
            QueueTaskId = queueTaskId,
            Status = "PENDING",
            StartedAt = DateTimeOffset.UtcNow,
        };

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        db.TaskExecutions.Add(record);
        await db.SaveChangesAsync(cancellationToken);
        return record;
    }

    public async Task UpdateTaskStatusAsync(int executionId, string status, IReadOnlyDictionary<string, object?>? result = null, CancellationToken cancellationToken = default)
    {
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var record = await db.TaskExecutions.FindAsync([executionId], cancellationToken);
        if (record is null)
        {
            return;
        }

        record.Status = status;
        if (result is not null)
        {
            record.Result = JsonSerializer.Serialize(result);
        }

        if (status is "SUCCESS" or "FAILURE")
        {
            record.CompletedAt = DateTimeOffset.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<TaskExecution?> GetExistingTaskAsync(string taskName,
        IReadOnlyDictionary<string, object?> taskArgs, Guid? queueTaskId,
        CancellationToken cancellationToken = default)
    {
        var argsHash = CreateArgsHash(taskName, taskArgs);
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.TaskExecutions.FirstOrDefaultAsync(
            t => t.QueueTaskId == queueTaskId && t.TaskName == taskName && t.TaskArgsHash == argsHash,
            cancellationToken);
    }

    public async Task<(bool ShouldExecute, TaskExecution? Existing)> ShouldExecuteTaskAsync(string taskName,
        IReadOnlyDictionary<string, object?> taskArgs, Guid? queueTaskId, int taskTimeLimit = 600,
        CancellationToken cancellationToken = default)
    {
        var existing = await GetExistingTaskAsync(taskName, taskArgs, queueTaskId, cancellationToken);

        if (existing is null)
            return (true, null);

        if (existing.Status == "SUCCESS")
        {
            return (false, existing);
        }

        if (existing.Status is "PENDING" or "STARTED" or "RETRY")
        {
            if (existing.StartedAt is { } startedAt)
            {
                var elapsed = (DateTimeOffset.UtcNow - startedAt).TotalSeconds;
                const int timeGap = 60;
                if (elapsed > taskTimeLimit + timeGap)
                {
                    return (true, existing);
                }
            }
            return (false, existing);
        }

        return (true, existing);
    }

    public async Task<int> CleanupOldTasksAsync(int timeRetentionSeconds = 86400,
        CancellationToken cancellationToken = default)
    {
        var cutoff = DateTimeOffset.UtcNow - TimeSpan.FromSeconds(timeRetentionSeconds);
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.TaskExecutions.Where(t => t.CreatedAt < cutoff).ExecuteDeleteAsync(cancellationToken);
    }
}
