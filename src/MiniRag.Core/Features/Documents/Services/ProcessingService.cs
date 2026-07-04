using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Requests;

namespace MiniRag.Core.Features.Documents.Services;

public sealed class ProcessingService : IProcessingService
{
    private readonly IDocumentExtractor _extractor;
    public ProcessingService(IDocumentExtractor extractor) => _extractor = extractor;
    public Task<IReadOnlyList<LoadedDocument>?> GetFileContentAsync(FileContentRequest request, CancellationToken cancellationToken = default) => _extractor.LoadAsync(request.ProjectId, request.FileId, cancellationToken);

    public IReadOnlyList<ProcessedChunk> ProcessFileContent(ProcessContentRequest request)
    {
        var chunks = new List<ProcessedChunk>();
        foreach (var document in request.FileContent)
        {
            foreach (var chunk in ProcessSimplerSplitter(document.PageContent, request.ChunkSize, request.OverlapSize, splitterTag: "\n"))
            {
                chunks.Add(chunk with { Metadata = document.Metadata });
            }
        }
        return chunks;
    }

    private static IReadOnlyList<ProcessedChunk> ProcessSimplerSplitter(string fullText, int chunkSize, int overlapSize, string splitterTag)
    {
        var lines = fullText
            .Split(splitterTag)
            .Select(d => d.Trim())
            .Where(d => d.Length > 1)
            .ToList();

        var chunks = new List<ProcessedChunk>();
        var currentChunk = string.Empty;
        var carriedOverlap = string.Empty;

        foreach (var line in lines)
        {
            currentChunk += line + splitterTag;
            if (currentChunk.Length >= chunkSize)
            {
                var text = currentChunk.Trim();
                if (text.Length > 0)
                {
                    chunks.Add(new ProcessedChunk(text, new Dictionary<string, object?>()));
                }

                carriedOverlap = overlapSize > 0 && text.Length > overlapSize
                    ? text[^overlapSize..] + splitterTag
                    : string.Empty;
                currentChunk = carriedOverlap;
            }
        }

        if (currentChunk.Length > carriedOverlap.Length)
        {
            var tail = currentChunk.Trim();
            if (tail.Length > 0)
            {
                chunks.Add(new ProcessedChunk(tail, new Dictionary<string, object?>()));
            }
        }

        return chunks;
    }
}
