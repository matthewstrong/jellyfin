namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// A share link together with its token. The token is only returned when it is created.
/// </summary>
public class ShareLinkTokenDto
{
    /// <summary>
    /// Gets or sets the share link.
    /// </summary>
    public required ShareLinkDto ShareLink { get; set; }

    /// <summary>
    /// Gets or sets the link token. Recipients open the web client at <c>/web/#/share/{token}</c>.
    /// </summary>
    public required string Token { get; set; }
}
