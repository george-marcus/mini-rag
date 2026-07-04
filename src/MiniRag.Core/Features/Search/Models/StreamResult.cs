using MiniRag.Core.Common;
namespace MiniRag.Core.Features.Search.Services;

public sealed record StreamResult(Result? Failure, IAsyncEnumerable<SseEvent>? Events);
