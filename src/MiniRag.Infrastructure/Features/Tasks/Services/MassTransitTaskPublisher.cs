using MassTransit;
using MiniRag.Core.Features.Tasks.Contracts;

namespace MiniRag.Infrastructure.Features.Tasks.Services;

public sealed class MassTransitTaskPublisher : ITaskQueuePublisher
{
    private readonly IBus _bus;
    private readonly ITaskResultStore _resultStore;

    public MassTransitTaskPublisher(IBus bus, ITaskResultStore resultStore)
    {
        _bus = bus;
        _resultStore = resultStore;
    }

    public async Task<string> PublishAsync<TMessage>(TMessage message,
        CancellationToken cancellationToken = default)
        where TMessage : class
    {
        var taskId = Guid.NewGuid().ToString();
        if (message is ITaskMessage taskMessage)
        {
            taskMessage.TaskId = taskId;
        }

        await _bus.Publish(message, cancellationToken);

        await _resultStore.SetStatusAsync(taskId, "PENDING", cancellationToken: cancellationToken);
        return taskId;
    }
}
