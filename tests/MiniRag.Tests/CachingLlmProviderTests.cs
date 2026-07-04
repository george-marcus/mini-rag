using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Contracts;
using MiniRag.Core.Features.Search.Services;
using NSubstitute;
using Xunit;

namespace MiniRag.Tests;

public sealed class CachingLlmProviderTests
{
    private sealed class InMemoryCacheStore : ICacheStore
    {
        private readonly Dictionary<string, byte[]> _store = new();

        public Task<byte[]?> GetAsync(string key, CancellationToken cancellationToken = default) =>
            Task.FromResult(_store.TryGetValue(key, out var value) ? value : null);

        public Task<IReadOnlyList<byte[]?>> GetManyAsync(IReadOnlyList<string> keys, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<byte[]?>>(keys.Select(k => _store.TryGetValue(k, out var v) ? v : null).ToList());

        public Task SetAsync(string key, byte[] value, TimeSpan? ttl, CancellationToken cancellationToken = default)
        {
            _store[key] = value;
            return Task.CompletedTask;
        }

        public Task SetManyAsync(IReadOnlyList<KeyValuePair<string, byte[]>> entries, TimeSpan? ttl, CancellationToken cancellationToken = default)
        {
            foreach (var entry in entries)
            {
                _store[entry.Key] = entry.Value;
            }
            return Task.CompletedTask;
        }
    }

    private static CachingLlmProvider Build(ILlmProvider inner, CacheSettings? cache = null)
    {
        var provider = new CachingLlmProvider(inner, new InMemoryCacheStore(), cache ?? new CacheSettings(), new LlmSettings());
        provider.SetGenerationModel("gen-model");
        provider.SetEmbeddingModel("embed-model", 3);
        return provider;
    }

    [Fact]
    public async Task Embed_SecondCallForSameText_HitsCacheAndSkipsInner()
    {
        var inner = Substitute.For<ILlmProvider>();
        inner.EmbedTextAsync(Arg.Any<IEnumerable<string>>(), DocumentType.Query, Arg.Any<CancellationToken>())
            .Returns(new List<float[]> { new float[] { 0.1f, 0.2f, 0.3f } });
        var provider = Build(inner);

        var first = await provider.EmbedTextAsync(new[] { "hello" }, DocumentType.Query);
        var second = await provider.EmbedTextAsync(new[] { "hello" }, DocumentType.Query);

        Assert.Equal(new float[] { 0.1f, 0.2f, 0.3f }, second![0]);
        Assert.Equal(first![0], second[0]);
        await inner.Received(1).EmbedTextAsync(Arg.Any<IEnumerable<string>>(), DocumentType.Query, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Embed_OnlyMissesAreSentToInner()
    {
        var inner = Substitute.For<ILlmProvider>();
        inner.EmbedTextAsync(Arg.Any<IEnumerable<string>>(), DocumentType.Document, Arg.Any<CancellationToken>())
            .Returns(ci => ((IEnumerable<string>)ci[0]).Select(_ => new float[] { 1f, 2f, 3f }).ToList());
        var provider = Build(inner);

        await provider.EmbedTextAsync(new[] { "a" }, DocumentType.Document);

        List<string>? secondBatch = null;
        inner.EmbedTextAsync(Arg.Do<IEnumerable<string>>(t => secondBatch = t.ToList()), DocumentType.Document, Arg.Any<CancellationToken>());
        var result = await provider.EmbedTextAsync(new[] { "a", "b" }, DocumentType.Document);

        Assert.Equal(2, result!.Count);
        Assert.Equal(new[] { "b" }, secondBatch);
    }

    [Fact]
    public async Task Generate_SecondCallForSamePrompt_HitsCache()
    {
        var inner = Substitute.For<ILlmProvider>();
        inner.GenerateTextAsync("prompt", Arg.Any<List<ChatMessage>>(), Arg.Any<int?>(), Arg.Any<float?>(), Arg.Any<CancellationToken>())
            .Returns("answer");
        var provider = Build(inner);

        var first = await provider.GenerateTextAsync("prompt", new List<ChatMessage>(), temperature: 0.1f);
        var second = await provider.GenerateTextAsync("prompt", new List<ChatMessage>(), temperature: 0.1f);

        Assert.Equal("answer", first);
        Assert.Equal("answer", second);
        await inner.Received(1).GenerateTextAsync("prompt", Arg.Any<List<ChatMessage>>(), Arg.Any<int?>(), Arg.Any<float?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Generate_HighTemperature_BypassesCache()
    {
        var inner = Substitute.For<ILlmProvider>();
        inner.GenerateTextAsync("prompt", Arg.Any<List<ChatMessage>>(), Arg.Any<int?>(), Arg.Any<float?>(), Arg.Any<CancellationToken>())
            .Returns("answer");
        var provider = Build(inner);

        await provider.GenerateTextAsync("prompt", new List<ChatMessage>(), temperature: 0.9f);
        await provider.GenerateTextAsync("prompt", new List<ChatMessage>(), temperature: 0.9f);

        await inner.Received(2).GenerateTextAsync("prompt", Arg.Any<List<ChatMessage>>(), Arg.Any<int?>(), Arg.Any<float?>(), Arg.Any<CancellationToken>());
    }
}
