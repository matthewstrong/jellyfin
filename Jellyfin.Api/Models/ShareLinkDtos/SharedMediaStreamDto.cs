namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// An audio or subtitle stream of a shared item.
/// </summary>
public class SharedMediaStreamDto
{
    /// <summary>
    /// Gets or sets the stream index.
    /// </summary>
    public int Index { get; set; }

    /// <summary>
    /// Gets or sets the display title.
    /// </summary>
    public string? DisplayTitle { get; set; }

    /// <summary>
    /// Gets or sets the language.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this is the default stream.
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this is a forced subtitle stream.
    /// </summary>
    public bool IsForced { get; set; }

    /// <summary>
    /// Gets or sets the relative url of a WebVTT file for a text subtitle stream. It already contains the viewer token.
    /// When <c>null</c>, the subtitle can only be burnt in by requesting playback info with its index.
    /// </summary>
    public string? DeliveryUrl { get; set; }
}
