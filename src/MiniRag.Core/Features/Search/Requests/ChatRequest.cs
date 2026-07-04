using System.ComponentModel.DataAnnotations;

namespace MiniRag.Core.Features.Search.Requests;

public sealed class ChatRequest
{
    public int ProjectId { get; set; }
    [Required]
    public string Text { get; set; } = default!;
    [Range(1, 100)]
    public int Limit { get; set; } = 5;

    public string? ConversationId { get; set; }
}
