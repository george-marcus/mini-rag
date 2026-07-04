using MiniRag.Core.Domain.Models;

namespace MiniRag.Core.Features.Search.Contracts;

public interface IConversationStore
{
    Task<IReadOnlyList<ChatMessage>?> GetAsync(string ownerId, string conversationId, CancellationToken cancellationToken = default);
    Task SaveAsync(string ownerId, string conversationId, IReadOnlyList<ChatMessage> history, CancellationToken cancellationToken = default);
}
