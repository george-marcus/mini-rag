namespace MiniRag.Core.Features.Security;

public static class Permissions
{
    public const string ClaimType = "permission";
    public const string AdminRole = "Admin";
    public const string DocumentRead = "document.read";
    public static IReadOnlyList<string> All { get; } = new[]
    {
        DocumentRead,
    };
}
