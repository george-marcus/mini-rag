using MassTransit;
using MiniRag.Core.Features.Tasks.Models;
using MiniRag.Core.Features.Tasks.Services;

namespace MiniRag.Worker.Features.Tasks.Consumers;

public sealed class ProcessProjectFilesConsumer : IConsumer<ProcessProjectFilesMessage>
{
    private readonly FileProcessingHandler _handler;

    public ProcessProjectFilesConsumer(FileProcessingHandler handler) => _handler = handler;

    public Task Consume(ConsumeContext<ProcessProjectFilesMessage> context) => _handler.ProcessAsync(context.Message, context.Message.TaskId, context.CancellationToken);
}
