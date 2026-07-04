using MassTransit;
using MiniRag.Core.Features.Tasks.Models;
using MiniRag.Core.Features.Tasks.Services;

namespace MiniRag.Worker.Features.Tasks.Consumers;

public sealed class ProcessAndPushWorkflowConsumer : IConsumer<ProcessAndPushWorkflowMessage>
{
    private readonly ProcessWorkflowHandler _handler;
    public ProcessAndPushWorkflowConsumer(ProcessWorkflowHandler handler) => _handler = handler;
    public Task Consume(ConsumeContext<ProcessAndPushWorkflowMessage> context) => _handler.RunAsync(context.Message, context.Message.TaskId, context.CancellationToken);
}
