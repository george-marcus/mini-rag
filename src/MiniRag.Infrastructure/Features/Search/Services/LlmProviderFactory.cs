using Microsoft.Extensions.Logging;
using MiniRag.Core.Configuration;
using MiniRag.Core.Constants;
using MiniRag.Core.Features.Search.Contracts;

namespace MiniRag.Infrastructure.Features.Search.Services;

public sealed class LlmProviderFactory : ILlmProviderFactory
{
    private readonly AppSettings _config;
    private readonly ILoggerFactory _loggerFactory;
    private readonly IHttpClientFactory _httpClientFactory;

    public LlmProviderFactory(AppSettings config, ILoggerFactory loggerFactory,
        IHttpClientFactory httpClientFactory)
    {
        _config = config;
        _loggerFactory = loggerFactory;
        _httpClientFactory = httpClientFactory;
    }

    public ILlmProvider? Create(LlmProvider provider)
    {
        return provider switch
        {
            LlmProvider.OpenAI => new OpenAiProvider(
                apiKey: _config.Llm.OpenAiApiKey,
                apiUrl: _config.Llm.OpenAiApiUrl,
                defaultInputMaxCharacters: _config.Llm.InputDefaultMaxCharacters,
                defaultGenerationMaxOutputTokens: _config.Llm.GenerationDefaultMaxTokens,
                defaultGenerationTemperature: _config.Llm.GenerationDefaultTemperature,
                logger: _loggerFactory.CreateLogger<OpenAiProvider>()),

            LlmProvider.Anthropic => new ClaudeProvider(
                apiKey: _config.Llm.AnthropicApiKey,
                apiUrl: _config.Llm.AnthropicApiUrl,
                defaultInputMaxCharacters: _config.Llm.InputDefaultMaxCharacters,
                defaultGenerationMaxOutputTokens: _config.Llm.GenerationDefaultMaxTokens,
                defaultGenerationTemperature: _config.Llm.GenerationDefaultTemperature,
                logger: _loggerFactory.CreateLogger<ClaudeProvider>()),

            LlmProvider.Ollama => new OllamaProvider(
                http: _httpClientFactory.CreateClient("ollama"),
                apiUrl: _config.Llm.OllamaApiUrl,
                defaultInputMaxCharacters: _config.Llm.InputDefaultMaxCharacters,
                defaultGenerationMaxOutputTokens: _config.Llm.GenerationDefaultMaxTokens,
                defaultGenerationTemperature: _config.Llm.GenerationDefaultTemperature,
                logger: _loggerFactory.CreateLogger<OllamaProvider>()),

            _ => null,
        };
    }
}
