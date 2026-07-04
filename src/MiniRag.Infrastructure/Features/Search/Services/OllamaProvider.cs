using Microsoft.Extensions.Logging;
using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Models;
using MiniRag.Core.Features.Search.Contracts;
using SharpToken;
using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace MiniRag.Infrastructure.Features.Search.Services;

public sealed class OllamaProvider : ILlmProvider
{
    private const string DefaultBaseUrl = "http://localhost:11434";

    private readonly HttpClient _http;
    private readonly int _defaultInputMaxCharacters;
    private readonly int _defaultGenerationMaxOutputTokens;
    private readonly float _defaultGenerationTemperature;
    private readonly ILogger<OllamaProvider> _logger;

    private string? _generationModelId;
    private string? _embeddingModelId;

    public OllamaProvider(HttpClient http, string? apiUrl, int defaultInputMaxCharacters,
        int defaultGenerationMaxOutputTokens, float defaultGenerationTemperature,
        ILogger<OllamaProvider> logger)
    {
        _http = http;
        _defaultInputMaxCharacters = defaultInputMaxCharacters;
        _defaultGenerationMaxOutputTokens = defaultGenerationMaxOutputTokens;
        _defaultGenerationTemperature = defaultGenerationTemperature;
        _logger = logger;

        _http.BaseAddress ??= new Uri(string.IsNullOrEmpty(apiUrl) ? DefaultBaseUrl : apiUrl);
    }

    public int? EmbeddingSize { get; private set; }

    public string SystemRole => OllamaRoles.System;
    public string UserRole => OllamaRoles.User;
    public string AssistantRole => OllamaRoles.Assistant;

    public void SetGenerationModel(string modelId) => _generationModelId = modelId;

    public void SetEmbeddingModel(string modelId, int embeddingSize)
    {
        _embeddingModelId = modelId;
        EmbeddingSize = embeddingSize;
    }

    public string ProcessText(string text) =>
        text.Length > _defaultInputMaxCharacters
            ? text[.._defaultInputMaxCharacters].Trim()
            : text.Trim();

    public async Task<string?> GenerateTextAsync(string prompt, List<ChatMessage> chatHistory,
        int? maxOutputTokens = null, float? temperature = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_generationModelId))
        {
            _logger.LogError("Generation model for Ollama was not set");
            return null;
        }

        var maxTokens = maxOutputTokens ?? _defaultGenerationMaxOutputTokens;
        var temp = temperature ?? _defaultGenerationTemperature;

        chatHistory.Add(ConstructPrompt(prompt, UserRole));

        var body = new Dictionary<string, object?>
        {
            ["model"] = _generationModelId,
            ["messages"] = chatHistory.Select(m => new Dictionary<string, object?>
            {
                ["role"] = m.Role,
                ["content"] = m.Content,
            }).ToList(),
            ["stream"] = false,
            ["options"] = new Dictionary<string, object?>
            {
                ["temperature"] = temp,
                ["num_predict"] = maxTokens,
            },
        };

        using var response = await _http.PostAsJsonAsync("/api/chat", body, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Error while generating text with Ollama: {Status}", response.StatusCode);
            return null;
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (!doc.RootElement.TryGetProperty("message", out var messageEl) ||
            !messageEl.TryGetProperty("content", out var contentEl) ||
            contentEl.GetString() is not { } text)
        {
            _logger.LogError("Error while generating text with Ollama");
            return null;
        }

        return text;
    }

    public async IAsyncEnumerable<string> GenerateTextStreamAsync(string prompt, List<ChatMessage> chatHistory, int? maxOutputTokens = null, float? temperature = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_generationModelId))
        {
            _logger.LogError("Generation model for Ollama was not set");
            yield break;
        }

        var maxTokens = maxOutputTokens ?? _defaultGenerationMaxOutputTokens;
        var temp = temperature ?? _defaultGenerationTemperature;

        chatHistory.Add(ConstructPrompt(prompt, UserRole));

        var body = new Dictionary<string, object?>
        {
            ["model"] = _generationModelId,
            ["messages"] = chatHistory.Select(m => new Dictionary<string, object?>
            {
                ["role"] = m.Role,
                ["content"] = m.Content,
            }).ToList(),
            ["stream"] = true,
            ["options"] = new Dictionary<string, object?>
            {
                ["temperature"] = temp,
                ["num_predict"] = maxTokens,
            },
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/chat") { Content = JsonContent.Create(body) };
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Error while streaming text with Ollama: {Status}", response.StatusCode);
            yield break;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);

        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            string? token = null;
            var done = false;
            try
            {
                using var doc = JsonDocument.Parse(line);
                if (doc.RootElement.TryGetProperty("message", out var messageEl) && messageEl.TryGetProperty("content", out var contentEl))
                {
                    token = contentEl.GetString();
                }
                done = doc.RootElement.TryGetProperty("done", out var doneEl) && doneEl.ValueKind == JsonValueKind.True;
            }
            catch (JsonException e)
            {
                _logger.LogError("Malformed Ollama stream chunk: {Message}", e.Message);
            }

            if (!string.IsNullOrEmpty(token))
            {
                yield return token;
            }
            if (done)
            {
                break;
            }
        }
    }

    public async Task<IReadOnlyList<float[]>?> EmbedTextAsync(IEnumerable<string> texts, DocumentType documentType,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(_embeddingModelId))
        {
            _logger.LogError("Embedding model for Ollama was not set");
            return null;
        }

        var body = new Dictionary<string, object?>
        {
            ["model"] = _embeddingModelId,
            ["input"] = texts.Select(ProcessText).ToList(),
        };

        using var response = await _http.PostAsJsonAsync("/api/embed", body, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _logger.LogError("Error while embedding text with Ollama: {Status}", response.StatusCode);
            return null;
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        if (!doc.RootElement.TryGetProperty("embeddings", out var embeddings) ||
            embeddings.ValueKind != JsonValueKind.Array)
        {
            _logger.LogError("Error while embedding text with Ollama");
            return null;
        }

        var result = new List<float[]>();
        foreach (var vec in embeddings.EnumerateArray())
            result.Add(vec.EnumerateArray().Select(x => x.GetSingle()).ToArray());

        return result;
    }

    private static readonly GptEncoding TokenEncoding = GptEncoding.GetEncoding("o200k_base");
    public Task<int> CountTokensAsync(string text, CancellationToken cancellationToken = default) => Task.FromResult(TokenEncoding.Encode(text).Count);
    public ChatMessage ConstructPrompt(string prompt, string role) => new(role, prompt);
}
