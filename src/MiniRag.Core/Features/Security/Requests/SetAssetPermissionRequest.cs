namespace MiniRag.Core.Features.Security.Requests;

public sealed class SetAssetPermissionRequest
{
    public int AssetId { get; set; }
    public string? Permission { get; set; }
}
