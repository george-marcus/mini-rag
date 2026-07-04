namespace MiniRag.Core.Features.Admin.Requests;

public sealed class RolePermissionRequest
{
    public string Role { get; set; } = default!;
    public string Permission { get; set; } = default!;
}
