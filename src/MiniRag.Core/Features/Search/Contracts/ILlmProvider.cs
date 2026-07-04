using MiniRag.Core.Constants;
using MiniRag.Core.Domain.Models;

namespace MiniRag.Core.Features.Search.Contracts;

public interface ILlmProvider
{
    int? EmbeddingSize { get; }
    string SystemRole { get; }
    string UserRole { get; }
    string AssistantRole { get; }
    string ProcessText(string text);

    void SetGenerationModel(string modelId);
    void SetEmbeddingModel(string modelId, int embeddingSize);
    Task<string?> GenerateTextAsync(string prompt, List<ChatMessage> chatHistory, int? maxOutputTokens = null, float? temperature = null, CancellationToken cancellationToken = default);
    IAsyncEnumerable<string> GenerateTextStreamAsync(string prompt, List<ChatMessage> chatHistory, int? maxOutputTokens = null, float? temperature = null, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<float[]>?> EmbedTextAsync(IEnumerable<string> texts, DocumentType documentType, CancellationToken cancellationToken = default);
    Task<int> CountTokensAsync(string text, CancellationToken cancellationToken = default);
    ChatMessage ConstructPrompt(string prompt, string role);
}

public interface ILlmProviderFactory
{
    ILlmProvider? Create(LlmProvider provider);
}
