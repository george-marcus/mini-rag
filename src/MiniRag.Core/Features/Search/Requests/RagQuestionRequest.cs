using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Domain.Models;

namespace MiniRag.Core.Features.Search.Requests;

public sealed class RagQuestionRequest
{
    public required Project Project { get; init; }
    public required string Query { get; init; }
    public IReadOnlyList<ChatMessage>? History { get; init; }
    public int Limit { get; init; } = 10;
    public RetrievedDocumentFilter? ResultFilter { get; init; }
}
