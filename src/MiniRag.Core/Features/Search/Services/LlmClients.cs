using MiniRag.Core.Features.Search.Contracts;
namespace MiniRag.Core.Features.Search.Services;

public sealed class LlmClients
{
    public required ILlmProvider Generation { get; init; }
    public required ILlmProvider Embedding { get; init; }
}
