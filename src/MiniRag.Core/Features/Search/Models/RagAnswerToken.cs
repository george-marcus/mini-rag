namespace MiniRag.Core.Features.Search.Models;

public sealed record RagAnswerToken(string Text) : RagStreamChunk;
