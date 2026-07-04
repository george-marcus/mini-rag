using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Documents.Contracts;
using MiniRag.Core.Features.Documents.Requests;
using MiniRag.Core.Features.Documents.Services;
using Xunit;

namespace MiniRag.Tests;

public sealed class ProcessingServiceTests
{
    private sealed class UnusedExtractor : IDocumentExtractor
    {
        public Task<IReadOnlyList<LoadedDocument>?> LoadAsync(int projectId, string fileId, CancellationToken cancellationToken = default)
            => throw new InvalidOperationException("extractor should not be used by ProcessFileContent");
    }

    private static ProcessingService Service() => new(new UnusedExtractor());

    private static ProcessContentRequest Request(string content, int chunkSize, int overlapSize) => new()
    {
        FileContent = new List<LoadedDocument> { new(content, new Dictionary<string, object?>()) },
        FileId = "file.txt",
        ChunkSize = chunkSize,
        OverlapSize = overlapSize,
    };

    [Fact]
    public void ShortContent_ProducesSingleChunk()
    {
        var chunks = Service().ProcessFileContent(Request("hello world", chunkSize: 1000, overlapSize: 0));

        var chunk = Assert.Single(chunks);
        Assert.Equal("hello world", chunk.PageContent);
    }

    [Fact]
    public void ContentBeyondChunkSize_SplitsIntoMultipleChunks()
    {
        var lines = string.Join("\n", Enumerable.Range(0, 20).Select(i => $"line-number-{i:D3}"));

        var chunks = Service().ProcessFileContent(Request(lines, chunkSize: 40, overlapSize: 0));

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => Assert.False(string.IsNullOrWhiteSpace(c.PageContent)));
    }

    [Fact]
    public void NoTrailingEmptyChunk_WhenContentEndsOnBoundary()
    {
        var lines = string.Join("\n", Enumerable.Range(0, 6).Select(_ => new string('x', 50)));
        var chunks = Service().ProcessFileContent(Request(lines, chunkSize: 40, overlapSize: 0));

        Assert.NotEmpty(chunks);
        Assert.All(chunks, c => Assert.False(string.IsNullOrEmpty(c.PageContent)));
    }

    [Fact]
    public void Overlap_CarriesTailOfPreviousChunkIntoNext()
    {
        var lines = string.Join("\n", Enumerable.Range(0, 10).Select(i => $"sentence{i}"));

        var noOverlap = Service().ProcessFileContent(Request(lines, chunkSize: 25, overlapSize: 0));
        var withOverlap = Service().ProcessFileContent(Request(lines, chunkSize: 25, overlapSize: 8));

        Assert.Equal(noOverlap[0].PageContent, withOverlap[0].PageContent);

        var previousTail = withOverlap[0].PageContent[^8..];
        Assert.StartsWith(previousTail, withOverlap[1].PageContent);
    }

    [Fact]
    public void PropagatesPerDocumentMetadataToChunks()
    {
        var request = new ProcessContentRequest
        {
            FileContent = new List<LoadedDocument>
            {
                new("first page content", new Dictionary<string, object?> { ["page"] = 1 }),
                new("second page content", new Dictionary<string, object?> { ["page"] = 2 }),
            },
            FileId = "doc.pdf",
            ChunkSize = 1000,
            OverlapSize = 0,
        };

        var chunks = Service().ProcessFileContent(request);

        Assert.All(chunks, c => Assert.True(c.Metadata.ContainsKey("page")));
        Assert.Contains(chunks, c => (int)c.Metadata["page"]! == 1);
        Assert.Contains(chunks, c => (int)c.Metadata["page"]! == 2);
    }

    [Fact]
    public void ZeroOverlap_ChunksDoNotRepeatPreviousTail()
    {
        var lines = string.Join("\n", Enumerable.Range(0, 10).Select(i => $"token-{i:D2}"));

        var chunks = Service().ProcessFileContent(Request(lines, chunkSize: 20, overlapSize: 0));

        for (var i = 1; i < chunks.Count; i++)
        {
            Assert.DoesNotContain(chunks[i - 1].PageContent, chunks[i].PageContent);
        }
    }
}
