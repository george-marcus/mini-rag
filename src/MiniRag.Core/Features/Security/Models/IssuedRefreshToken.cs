namespace MiniRag.Core.Features.Security.Models;

public sealed record IssuedRefreshToken(string Token, DateTimeOffset ExpiresAt);
