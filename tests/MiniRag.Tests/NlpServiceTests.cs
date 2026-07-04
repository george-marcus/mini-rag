using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Entities;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Search.Requests;
using MiniRag.Core.Features.Search.Services;
using NSubstitute;
using Xunit;

namespace MiniRag.Tests;

public sealed class NlpServiceTests
{
    private static (NlpService Service, ILlmProvider Embedding, IVectorDbProvider VectorDb) Build(
        int? embeddingSize, int defaultVectorSize = 0)
    {
        var embedding = Substitute.For<ILlmProvider>();
        embedding.EmbeddingSize.Returns(embeddingSize);

        var vectorDb = Substitute.For<IVectorDbProvider>();
        vectorDb.DefaultVectorSize.Returns(defaultVectorSize);

        var clients = new LlmClients { Generation = Substitute.For<ILlmProvider>(), Embedding = embedding };
        var service = new NlpService(clients, vectorDb, Substitute.For<ITemplateParser>(), new MmrReranker(), new RetrievalSettings());
        return (service, embedding, vectorDb);
    }

    private static VectorIndexRequest IndexRequest() => new()
    {
        Project = new Project { ProjectId = 7 },
        Chunks = new List<DataChunk> { new() { ChunkText = "hello", ChunkProjectId = 7, ChunkAssetId = 1 } },
        ChunkIds = new List<int> { 1 },
    };

    [Fact]
    public void CollectionName_UsesEmbeddingSize_NotVectorDbDefault()
    {
        var (service, _, _) = Build(embeddingSize: 1536, defaultVectorSize: 999);

        Assert.Equal("collection_1536_7", service.CreateCollectionName(7));
    }

    [Fact]
    public async Task Index_ReturnsFalse_WhenEmbeddingDimensionUnknown()
    {
        var (service, embedding, _) = Build(embeddingSize: null, defaultVectorSize: 0);

        var ok = await service.IndexIntoVectorDbAsync(IndexRequest());

        Assert.False(ok);
        await embedding.DidNotReceive().EmbedTextAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<DocumentType>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Index_ReturnsFalse_AndDoesNotInsert_OnDimensionMismatch()
    {
        var (service, embedding, vectorDb) = Build(embeddingSize: 3);

        embedding.EmbedTextAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<DocumentType>(), Arg.Any<CancellationToken>())
            .Returns(new List<float[]> { new float[] { 0.1f, 0.2f } });

        var ok = await service.IndexIntoVectorDbAsync(IndexRequest());

        Assert.False(ok);
        await vectorDb.DidNotReceiveWithAnyArgs().InsertManyAsync(default!, default!, default!, default, default, default, default);
    }

    [Fact]
    public async Task Index_Succeeds_WhenDimensionsMatch()
    {
        var (service, embedding, vectorDb) = Build(embeddingSize: 3);
        embedding.EmbedTextAsync(Arg.Any<IEnumerable<string>>(), Arg.Any<DocumentType>(), Arg.Any<CancellationToken>())
            .Returns(new List<float[]> { new float[] { 0.1f, 0.2f, 0.3f } });
        vectorDb.InsertManyAsync(default!, default!, default!, default, default, default, default)
            .ReturnsForAnyArgs(true);

        var ok = await service.IndexIntoVectorDbAsync(IndexRequest());

        Assert.True(ok);
        await vectorDb.ReceivedWithAnyArgs(1).InsertManyAsync(default!, default!, default!, default, default, default, default);
    }
}
