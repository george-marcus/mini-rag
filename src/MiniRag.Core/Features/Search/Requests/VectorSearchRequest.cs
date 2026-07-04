using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Domain.Entities;

namespace MiniRag.Core.Features.Search.Requests;

public sealed class VectorSearchRequest
{
    public required Project Project { get; init; }
    public required string Text { get; init; }
    public int Limit { get; init; } = 10;
    public RetrievedDocumentFilter? ResultFilter { get; init; }
}
