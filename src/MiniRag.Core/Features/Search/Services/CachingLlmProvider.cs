using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Contracts;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace MiniRag.Core.Features.Search.Services;

public sealed class CachingLlmProvider : ILlmProvider
{
    private readonly ILlmProvider _inner;
    private readonly ICacheStore _cache;
    private readonly bool _cacheEmbeddings;
    private readonly bool _cacheGeneration;
    private readonly TimeSpan _embeddingTtl;
    private readonly TimeSpan _generationTtl;
    private readonly float _maxTemperatureToCache;
    private readonly int _defaultMaxOutputTokens;
    private readonly float _defaultTemperature;

    private string? _generationModelId;
    private string? _embeddingModelId;

    public CachingLlmProvider(ILlmProvider inner, ICacheStore cache, CacheSettings cache_settings, LlmSettings llm)
    {
        _inner = inner;
        _cache = cache;
        _cacheEmbeddings = cache_settings.CacheEmbeddings;
        _cacheGeneration = cache_settings.CacheGeneration;
        _embeddingTtl = TimeSpan.FromSeconds(cache_settings.EmbeddingTtlSeconds);
        _generationTtl = TimeSpan.FromSeconds(cache_settings.GenerationTtlSeconds);
        _maxTemperatureToCache = cache_settings.GenerationMaxTemperatureToCache;
        _defaultMaxOutputTokens = llm.GenerationDefaultMaxTokens;
        _defaultTemperature = llm.GenerationDefaultTemperature;
    }

    public int? EmbeddingSize => _inner.EmbeddingSize;
    public string SystemRole => _inner.SystemRole;
    public string UserRole => _inner.UserRole;
    public string AssistantRole => _inner.AssistantRole;
    public string ProcessText(string text) => _inner.ProcessText(text);
    public ChatMessage ConstructPrompt(string prompt, string role) => _inner.ConstructPrompt(prompt, role);
    public Task<int> CountTokensAsync(string text, CancellationToken cancellationToken = default) => _inner.CountTokensAsync(text, cancellationToken);

    public void SetGenerationModel(string modelId)
    {
        _generationModelId = modelId;
        _inner.SetGenerationModel(modelId);
    }

    public void SetEmbeddingModel(string modelId, int embeddingSize)
    {
        _embeddingModelId = modelId;
        _inner.SetEmbeddingModel(modelId, embeddingSize);
    }

    public async Task<IReadOnlyList<float[]>?> EmbedTextAsync(IEnumerable<string> texts, DocumentType documentType, CancellationToken cancellationToken = default)
    {
        var inputs = texts as IReadOnlyList<string> ?? texts.ToList();
        if (!_cacheEmbeddings || inputs.Count == 0)
        {
            return await _inner.EmbedTextAsync(inputs, documentType, cancellationToken);
        }

        var keys = new string[inputs.Count];
        for (var i = 0; i < inputs.Count; i++)
        {
            keys[i] = EmbeddingKey(documentType, inputs[i]);
        }

        var cached = await _cache.GetManyAsync(keys, cancellationToken);
        var result = new float[inputs.Count][];
        var missIndexes = new List<int>();
        var missTexts = new List<string>();
        for (var i = 0; i < inputs.Count; i++)
        {
            if (cached[i] is byte[] bytes)
            {
                result[i] = BytesToFloats(bytes);
            }
            else
            {
                missIndexes.Add(i);
                missTexts.Add(inputs[i]);
            }
        }

        if (missTexts.Count == 0)
        {
            return result;
        }

        var fresh = await _inner.EmbedTextAsync(missTexts, documentType, cancellationToken);
        if (fresh is null || fresh.Count != missTexts.Count)
        {
            return fresh is null ? null : await _inner.EmbedTextAsync(inputs, documentType, cancellationToken);
        }

        var toStore = new List<KeyValuePair<string, byte[]>>(missIndexes.Count);
        for (var j = 0; j < missIndexes.Count; j++)
        {
            var index = missIndexes[j];
            result[index] = fresh[j];
            toStore.Add(new KeyValuePair<string, byte[]>(keys[index], FloatsToBytes(fresh[j])));
        }
        await _cache.SetManyAsync(toStore, _embeddingTtl, cancellationToken);

        return result;
    }

    public async Task<string?> GenerateTextAsync(string prompt, List<ChatMessage> chatHistory, int? maxOutputTokens = null, float? temperature = null, CancellationToken cancellationToken = default)
    {
        var temp = temperature ?? _defaultTemperature;
        if (!ShouldCacheGeneration(temp))
        {
            return await _inner.GenerateTextAsync(prompt, chatHistory, maxOutputTokens, temperature, cancellationToken);
        }

        var key = GenerationKey(prompt, chatHistory, maxOutputTokens ?? _defaultMaxOutputTokens, temp);
        var cached = await _cache.GetAsync(key, cancellationToken);
        if (cached is not null)
        {
            return Encoding.UTF8.GetString(cached);
        }

        var answer = await _inner.GenerateTextAsync(prompt, chatHistory, maxOutputTokens, temperature, cancellationToken);
        if (!string.IsNullOrEmpty(answer))
        {
            await _cache.SetAsync(key, Encoding.UTF8.GetBytes(answer), _generationTtl, cancellationToken);
        }
        return answer;
    }

    public async IAsyncEnumerable<string> GenerateTextStreamAsync(string prompt, List<ChatMessage> chatHistory, int? maxOutputTokens = null, float? temperature = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var temp = temperature ?? _defaultTemperature;
        if (!ShouldCacheGeneration(temp))
        {
            await foreach (var token in _inner.GenerateTextStreamAsync(prompt, chatHistory, maxOutputTokens, temperature, cancellationToken))
            {
                yield return token;
            }
            yield break;
        }

        var key = GenerationKey(prompt, chatHistory, maxOutputTokens ?? _defaultMaxOutputTokens, temp);
        var cached = await _cache.GetAsync(key, cancellationToken);
        if (cached is not null)
        {
            yield return Encoding.UTF8.GetString(cached);
            yield break;
        }

        var builder = new StringBuilder();
        await foreach (var token in _inner.GenerateTextStreamAsync(prompt, chatHistory, maxOutputTokens, temperature, cancellationToken))
        {
            builder.Append(token);
            yield return token;
        }

        if (builder.Length > 0)
        {
            await _cache.SetAsync(key, Encoding.UTF8.GetBytes(builder.ToString()), _generationTtl, cancellationToken);
        }
    }

    private bool ShouldCacheGeneration(float temperature) => _cacheGeneration && temperature <= _maxTemperatureToCache;

    private string EmbeddingKey(DocumentType documentType, string text)
    {
        var hash = Sha256Hex($"{_embeddingModelId}\u001F{(int)documentType}\u001F{text}");
        return $"minirag:cache:embed:{hash}";
    }

    private string GenerationKey(string prompt, IReadOnlyList<ChatMessage> chatHistory, int maxOutputTokens, float temperature)
    {
        var payload = JsonSerializer.Serialize(new
        {
            model = _generationModelId,
            maxOutputTokens,
            temperature,
            history = chatHistory,
            prompt,
        });
        return $"minirag:cache:gen:{Sha256Hex(payload)}";
    }

    private static string Sha256Hex(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static byte[] FloatsToBytes(float[] values)
    {
        var bytes = new byte[values.Length * sizeof(float)];
        Buffer.BlockCopy(values, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private static float[] BytesToFloats(byte[] bytes)
    {
        var values = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, values, 0, bytes.Length);
        return values;
    }
}
