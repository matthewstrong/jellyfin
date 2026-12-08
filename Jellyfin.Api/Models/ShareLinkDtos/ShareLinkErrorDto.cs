using MediaBrowser.Model.ShareLinks;

namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// The reason a share link request was refused.
/// </summary>
public class ShareLinkErrorDto
{
    /// <summary>
    /// Gets or sets the status.
    /// </summary>
    public ShareLinkAccessStatus Status { get; set; }
}
