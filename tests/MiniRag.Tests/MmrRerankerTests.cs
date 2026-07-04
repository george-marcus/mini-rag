using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Services;
using Xunit;

namespace MiniRag.Tests;

public sealed class MmrRerankerTests
{
    private static RetrievedDocument Doc(string text, double score, int id) =>
        new() { Text = text, Score = score, ChunkId = id };

    [Fact]
    public void ReturnsAll_WhenCandidatesFitWithinLimit()
    {
        var docs = new List<RetrievedDocument> { Doc("a", 1.0, 1), Doc("b", 0.5, 2) };

        var result = new MmrReranker().Rerank("q", docs, limit: 5);

        Assert.Equal(2, result.Count);
    }

    [Fact]
    public void TrimsToLimit()
    {
        var docs = Enumerable.Range(0, 6).Select(i => Doc($"doc {i} unique words {i}", 1.0 - (i * 0.1), i)).ToList();

        var result = new MmrReranker().Rerank("q", docs, limit: 3);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public void PicksHighestRelevanceFirst()
    {
        var docs = new List<RetrievedDocument>
        {
            Doc("alpha unique terms", 0.20, 1),
            Doc("bravo distinct words", 0.90, 2),
            Doc("charlie separate tokens", 0.50, 3),
            Doc("delta other stuff", 0.40, 4),
        };

        var result = new MmrReranker().Rerank("q", docs, limit: 2);

        Assert.Equal(2, result[0].ChunkId);
    }

    [Fact]
    public void DemotesNearDuplicate_InFavorOfDiversity()
    {
        var docs = new List<RetrievedDocument>
        {
            Doc("machine learning models train on data", 1.00, 1),
            Doc("ocean tides follow the lunar cycle", 0.90, 2),
            Doc("machine learning models train on data sets", 0.85, 3),
        };

        var result = new MmrReranker(lambda: 0.7).Rerank("q", docs, limit: 2);

        Assert.Equal(1, result[0].ChunkId);
        Assert.Equal(2, result[1].ChunkId);
    }

    [Fact]
    public void EmptyLimit_ReturnsEmpty()
    {
        var docs = new List<RetrievedDocument> { Doc("a", 1.0, 1) };

        Assert.Empty(new MmrReranker().Rerank("q", docs, limit: 0));
    }
}
