using MiniRag.Core.Domain.Models;

namespace MiniRag.Core.Features.Documents.Contracts;

public interface IDocumentExtractor
{
    Task<IReadOnlyList<LoadedDocument>?> LoadAsync(int projectId, string fileId, CancellationToken cancellationToken = default);
}
