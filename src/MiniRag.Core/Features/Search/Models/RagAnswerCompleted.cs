using MiniRag.Core.Domain.Models;
namespace MiniRag.Core.Features.Search.Models;

public sealed record RagAnswerCompleted(string? Answer, IReadOnlyList<ChatMessage>? ChatHistory, IReadOnlyList<RetrievedDocument>? Sources) : RagStreamChunk;
