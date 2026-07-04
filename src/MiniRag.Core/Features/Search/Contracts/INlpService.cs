using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Models;
using MiniRag.Core.Features.Search.Requests;

namespace MiniRag.Core.Features.Search.Contracts;

public delegate Task<IReadOnlyList<RetrievedDocument>> RetrievedDocumentFilter(IReadOnlyList<RetrievedDocument> documents, CancellationToken cancellationToken);

public interface INlpService
{
    string CreateCollectionName(int projectId);
    Task<bool> ResetVectorDbCollectionAsync(Project project, CancellationToken cancellationToken = default);
    Task<object?> GetVectorDbCollectionInfoAsync(Project project, CancellationToken cancellationToken = default);
    Task<bool> IndexIntoVectorDbAsync(VectorIndexRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RetrievedDocument>?> SearchVectorDbCollectionAsync(VectorSearchRequest request, CancellationToken cancellationToken = default);
    Task<RagAnswer> AnswerRagQuestionAsync(RagQuestionRequest request, CancellationToken cancellationToken = default);
    IAsyncEnumerable<RagStreamChunk> AnswerRagQuestionStreamAsync(RagQuestionRequest request, CancellationToken cancellationToken = default);
}
