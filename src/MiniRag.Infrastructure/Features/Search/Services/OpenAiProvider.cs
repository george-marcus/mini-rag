using Microsoft.Extensions.Logging;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Search.Contracts;
using OpenAI;
using OpenAI.Chat;
using SharpToken;
using System.ClientModel;
using System.Runtime.CompilerServices;
using ChatMessage = MiniRag.Core.Domain.Models.ChatMessage;

namespace MiniRag.Infrastructure.Features.Search.Services;

public sealed class OpenAiProvider : ILlmProvider
{
    private readonly OpenAIClient? _client;
    private readonly int _defaultInputMaxCharacters;
    private readonly int _defaultGenerationMaxOutputTokens;
    private readonly float _defaultGenerationTemperature;
    private readonly ILogger<OpenAiProvider> _logger;

    private string? _generationModelId;
    private string? _embeddingModelId;

    public OpenAiProvider(string? apiKey, string? apiUrl, int defaultInputMaxCharacters,
        int defaultGenerationMaxOutputTokens, float defaultGenerationTemperature,
        ILogger<OpenAiProvider> logger)
    {
        _defaultInputMaxCharacters = defaultInputMaxCharacters;
        _defaultGenerationMaxOutputTokens = defaultGenerationMaxOutputTokens;
        _defaultGenerationTemperature = defaultGenerationTemperature;
        _logger = logger;

        if (!string.IsNullOrEmpty(apiKey))
        {
            var options = new OpenAIClientOptions();
            if (!string.IsNullOrEmpty(apiUrl))
                options.Endpoint = new Uri(apiUrl);
            _client = new OpenAIClient(new ApiKeyCredential(apiKey), options);
        }
    }

    public int? EmbeddingSize { get; private set; }

    public string SystemRole => OpenAiRoles.System;
    public string UserRole => OpenAiRoles.User;
    public string AssistantRole => OpenAiRoles.Assistant;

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
        if (_client is null)
        {
            _logger.LogError("OpenAI client was not set");
            return null;
        }
        if (string.IsNullOrEmpty(_generationModelId))
        {
            _logger.LogError("Generation model for OpenAI was not set");
            return null;
        }

        var maxTokens = maxOutputTokens ?? _defaultGenerationMaxOutputTokens;
        var temp = temperature ?? _defaultGenerationTemperature;

        chatHistory.Add(ConstructPrompt(prompt, UserRole));

        var messages = chatHistory.Select(ToOpenAiMessage).ToList();
        var options = new ChatCompletionOptions
        {
            MaxOutputTokenCount = maxTokens,
            Temperature = temp,
        };

        var chatClient = _client.GetChatClient(_generationModelId);
        ClientResult<ChatCompletion> result = await chatClient.CompleteChatAsync(messages, options, cancellationToken);

        var completion = result.Value;
        if (completion is null || completion.Content.Count == 0)
        {
            _logger.LogError("Error while generating text with OpenAI");
            return null;
        }

        return completion.Content[0].Text;
    }

    public async IAsyncEnumerable<string> GenerateTextStreamAsync(string prompt, List<ChatMessage> chatHistory, int? maxOutputTokens = null, float? temperature = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (_client is null || string.IsNullOrEmpty(_generationModelId))
        {
            _logger.LogError("OpenAI client/model was not set");
            yield break;
        }

        var maxTokens = maxOutputTokens ?? _defaultGenerationMaxOutputTokens;
        var temp = temperature ?? _defaultGenerationTemperature;

        chatHistory.Add(ConstructPrompt(prompt, UserRole));

        var messages = chatHistory.Select(ToOpenAiMessage).ToList();
        var options = new ChatCompletionOptions
        {
            MaxOutputTokenCount = maxTokens,
            Temperature = temp,
        };

        var chatClient = _client.GetChatClient(_generationModelId);
        await foreach (var update in chatClient.CompleteChatStreamingAsync(messages, options, cancellationToken))
        {
            foreach (var part in update.ContentUpdate)
            {
                if (!string.IsNullOrEmpty(part.Text))
                {
                    yield return part.Text;
                }
            }
        }
    }

    public async Task<IReadOnlyList<float[]>?> EmbedTextAsync(IEnumerable<string> texts, DocumentType documentType,
        CancellationToken cancellationToken = default)
    {
        if (_client is null)
        {
            _logger.LogError("OpenAI client was not set");
            return null;
        }
        if (string.IsNullOrEmpty(_embeddingModelId))
        {
            _logger.LogError("Embedding model for OpenAI was not set");
            return null;
        }

        var inputs = texts.ToList();
        var embeddingClient = _client.GetEmbeddingClient(_embeddingModelId);
        var response = await embeddingClient.GenerateEmbeddingsAsync(inputs, cancellationToken: cancellationToken);

        if (response?.Value is null || response.Value.Count == 0)
        {
            _logger.LogError("Error while embedding text with OpenAI");
            return null;
        }

        return response.Value.Select(e => e.ToFloats().ToArray()).ToList();
    }

    public Task<int> CountTokensAsync(string text, CancellationToken cancellationToken = default)
    {
        var model = _generationModelId ?? _embeddingModelId;
        GptEncoding encoding;
        try
        {
            encoding = string.IsNullOrEmpty(model)
                ? GptEncoding.GetEncoding("o200k_base")
                : GptEncoding.GetEncodingForModel(model);
        }
        catch (Exception)
        {
            encoding = GptEncoding.GetEncoding("o200k_base");
        }

        return Task.FromResult(encoding.Encode(text).Count);
    }

    public ChatMessage ConstructPrompt(string prompt, string role) => new(role, prompt);

    private static OpenAI.Chat.ChatMessage ToOpenAiMessage(ChatMessage message) => message.Role switch
    {
        OpenAiRoles.System => new SystemChatMessage(message.Content),
        OpenAiRoles.Assistant => new AssistantChatMessage(message.Content),
        _ => new UserChatMessage(message.Content),
    };
}
