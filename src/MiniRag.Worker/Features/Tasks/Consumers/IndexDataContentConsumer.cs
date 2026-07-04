using MassTransit;
using MiniRag.Core.Features.Tasks.Models;
using MiniRag.Core.Features.Tasks.Services;

namespace MiniRag.Worker.Features.Tasks.Consumers;

public sealed class IndexDataContentConsumer : IConsumer<IndexDataContentMessage>
{
    private readonly DataIndexingHandler _handler;
    public IndexDataContentConsumer(DataIndexingHandler handler) => _handler = handler;
    public Task Consume(ConsumeContext<IndexDataContentMessage> context) => _handler.IndexAsync(context.Message, context.Message.TaskId, context.CancellationToken);
}
