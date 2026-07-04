using MiniRag.Core.Domain.Models;

namespace MiniRag.Core.Features.Search.Contracts;

public interface IReranker
{
    IReadOnlyList<RetrievedDocument> Rerank(string query, IReadOnlyList<RetrievedDocument> candidates, int limit);
}
