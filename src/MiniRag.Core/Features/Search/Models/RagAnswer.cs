using MiniRag.Core.Domain.Models;
namespace MiniRag.Core.Features.Search.Models;

public sealed record RagAnswer(string? Answer, string? FullPrompt, IReadOnlyList<ChatMessage>? ChatHistory, IReadOnlyList<RetrievedDocument>? Sources = null);
