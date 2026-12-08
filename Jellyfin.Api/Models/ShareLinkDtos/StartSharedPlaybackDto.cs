namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// A request to start playing or downloading a shared item.
/// </summary>
public class StartSharedPlaybackDto
{
    /// <summary>
    /// Gets or sets a value indicating whether to download the item instead of streaming it.
    /// </summary>
    public bool Download { get; set; }
}
