namespace MiniRag.Core.Features.Tasks.Contracts;

public interface ITaskQueuePublisher
{
    Task<string> PublishAsync<TMessage>(TMessage message, CancellationToken cancellationToken = default) where TMessage : class;
}
