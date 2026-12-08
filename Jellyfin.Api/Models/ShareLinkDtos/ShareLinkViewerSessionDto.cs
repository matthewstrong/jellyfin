namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// The result of redeeming a share link.
/// </summary>
public class ShareLinkViewerSessionDto
{
    /// <summary>
    /// Gets or sets the viewer token. Send it as the access token in the authorization header, or as the
    /// <c>ApiKey</c> query parameter, to the share link viewer endpoints.
    /// </summary>
    public required string ViewerToken { get; set; }

    /// <summary>
    /// Gets or sets the shared content.
    /// </summary>
    public required SharedContentDto Content { get; set; }
}
