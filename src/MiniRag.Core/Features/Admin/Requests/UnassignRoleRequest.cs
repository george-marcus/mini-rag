namespace MiniRag.Core.Features.Admin.Requests;

public sealed class UnassignRoleRequest
{
    public string UserId { get; set; } = default!;
    public string Role { get; set; } = default!;
}
