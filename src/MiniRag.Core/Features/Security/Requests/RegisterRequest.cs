namespace MiniRag.Core.Features.Security.Requests;

public sealed class RegisterRequest
{
    public string Username { get; set; } = default!;
    public string Password { get; set; } = default!;
}
