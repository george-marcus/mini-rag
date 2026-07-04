using Anthropic;
using Anthropic.Models.Messages;
using Microsoft.Extensions.Logging;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Search.Contracts;
using System.Runtime.CompilerServices;
using ChatMessage = MiniRag.Core.Domain.Models.ChatMessage;

namespace MiniRag.Infrastructure.Features.Search.Services;

public sealed class ClaudeProvider : ILlmProvider
{
    private readonly AnthropicClient? _client;
    private readonly int _defaultInputMaxCharacters;
    private readonly int _defaultGenerationMaxOutputTokens;
    private readonly float _defaultGenerationTemperature;
    private readonly ILogger<ClaudeProvider> _logger;

    private string? _generationModelId;

    public ClaudeProvider(string? apiKey, string? apiUrl, int defaultInputMaxCharacters,
        int defaultGenerationMaxOutputTokens, float defaultGenerationTemperature,
        ILogger<ClaudeProvider> logger)
    {
        _defaultInputMaxCharacters = defaultInputMaxCharacters;
        _defaultGenerationMaxOutputTokens = defaultGenerationMaxOutputTokens;
        _defaultGenerationTemperature = defaultGenerationTemperature;
        _logger = logger;

        if (!string.IsNullOrEmpty(apiKey))
        {
            _client = string.IsNullOrEmpty(apiUrl)
                ? new AnthropicClient { ApiKey = apiKey }
                : new AnthropicClient { ApiKey = apiKey, BaseUrl = apiUrl };
        }
    }

    public int? EmbeddingSize => null;

    public string SystemRole => AnthropicRoles.System;
    public string UserRole => AnthropicRoles.User;
    public string AssistantRole => AnthropicRoles.Assistant;

    public void SetGenerationModel(string modelId) => _generationModelId = modelId;

    public void SetEmbeddingModel(string modelId, int embeddingSize) =>
        _logger.LogError("Anthropic does not provide an embedding API; use a different embedding backend");

    public string ProcessText(string text) =>
        text.Length > _defaultInputMaxCharacters
            ? text[.._defaultInputMaxCharacters].Trim()
            : text.Trim();

    public async Task<string?> GenerateTextAsync(string prompt, List<ChatMessage> chatHistory,
        int? maxOutputTokens = null, float? temperature = null, CancellationToken cancellationToken = default)
    {
        if (_client is null)
        {
            _logger.LogError("Anthropic client was not set");
            return null;
        }
        if (string.IsNullOrEmpty(_generationModelId))
        {
            _logger.LogError("Generation model for Anthropic was not set");
            return null;
        }

        var maxTokens = maxOutputTokens ?? _defaultGenerationMaxOutputTokens;

        var parameters = BuildParameters(prompt, chatHistory, maxTokens);

        var response = await _client.Messages.Create(parameters);

        var text = response.Content
            .Select(b => b.Value)
            .OfType<TextBlock>()
            .Select(b => b.Text)
            .FirstOrDefault();

        if (string.IsNullOrEmpty(text))
        {
            _logger.LogError("Error while generating text with Anthropic");
            return null;
        }

        return text;
    }

    public async IAsyncEnumerable<string> GenerateTextStreamAsync(string prompt, List<ChatMessage> chatHistory, int? maxOutputTokens = null, float? temperature = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (_client is null || string.IsNullOrEmpty(_generationModelId))
        {
            _logger.LogError("Anthropic client/model was not set");
            yield break;
        }

        var maxTokens = maxOutputTokens ?? _defaultGenerationMaxOutputTokens;
        var parameters = BuildParameters(prompt, chatHistory, maxTokens);

        await foreach (var evt in _client.Messages.CreateStreaming(parameters, cancellationToken))
        {
            if (evt.TryPickContentBlockDelta(out var deltaEvent) &&
                deltaEvent.Delta.TryPickText(out var textDelta) &&
                !string.IsNullOrEmpty(textDelta.Text))
            {
                yield return textDelta.Text;
            }
        }
    }

    private MessageCreateParams BuildParameters(string prompt, List<ChatMessage> chatHistory, int maxTokens)
    {
        var systemText = string.Join("\n\n", chatHistory.Where(m => m.Role == SystemRole).Select(m => m.Content));

        var conversation = chatHistory.Where(m => m.Role != SystemRole).ToList();

        var messages = new List<MessageParam>(conversation.Count + 1);
        for (var i = 0; i < conversation.Count; i++)
        {
            messages.Add(ToClaudeMessage(conversation[i], cachePrefix: i == conversation.Count - 1));
        }

        messages.Add(ToClaudeMessage(ConstructPrompt(prompt, UserRole)));

        return new MessageCreateParams
        {
            Model = _generationModelId!,
            MaxTokens = maxTokens,
            Messages = messages,
            System = string.IsNullOrEmpty(systemText)
                ? null
                : new List<TextBlockParam>
                {
                    new() { Text = systemText, CacheControl = new CacheControlEphemeral() },
                },
        };
    }

    public Task<IReadOnlyList<float[]>?> EmbedTextAsync(IEnumerable<string> texts, DocumentType documentType, CancellationToken cancellationToken = default)
    {
        _logger.LogError("Anthropic does not provide an embedding API; use a different embedding backend");
        return Task.FromResult<IReadOnlyList<float[]>?>(null);
    }

    public async Task<int> CountTokensAsync(string text, CancellationToken cancellationToken = default)
    {
        if (_client is null || string.IsNullOrEmpty(_generationModelId))
        {
            _logger.LogError("Anthropic client/model not set; falling back to character estimate");
            return EstimateTokens(text);
        }

        try
        {
            var result = await _client.Messages.CountTokens(new MessageCountTokensParams
            {
                Model = _generationModelId,
                Messages = [new() { Role = Role.User, Content = text }],
            });
            return (int)result.InputTokens;
        }
        catch (Exception e)
        {
            _logger.LogError("Error counting tokens with Anthropic: {Message}", e.Message);
            return EstimateTokens(text);
        }
    }

    private static int EstimateTokens(string text) => (int)Math.Ceiling(text.Length / 4.0);

    public ChatMessage ConstructPrompt(string prompt, string role) => new(role, prompt);

    private static MessageParam ToClaudeMessage(ChatMessage message, bool cachePrefix = false)
    {
        var role = message.Role == AnthropicRoles.Assistant ? Role.Assistant : Role.User;
        return cachePrefix
            ? new MessageParam
            {
                Role = role,
                Content = new List<ContentBlockParam>
                {
                    new TextBlockParam { Text = message.Content, CacheControl = new CacheControlEphemeral() },
                },
            }
            : new MessageParam
            {
                Role = role,
                Content = message.Content,
            };
    }
}
