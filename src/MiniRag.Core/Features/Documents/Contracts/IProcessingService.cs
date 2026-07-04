using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Documents.Requests;

namespace MiniRag.Core.Features.Documents.Contracts;

public sealed record ProcessedChunk(string PageContent, IReadOnlyDictionary<string, object?> Metadata);

public interface IProcessingService
{
    Task<IReadOnlyList<LoadedDocument>?> GetFileContentAsync(FileContentRequest request, CancellationToken cancellationToken = default);
    IReadOnlyList<ProcessedChunk> ProcessFileContent(ProcessContentRequest request);
}
