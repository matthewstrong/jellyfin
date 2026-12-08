namespace Jellyfin.Api.Auth.ShareLinkPolicy;

/// <summary>
/// The kind of media access a share link viewer needs.
/// </summary>
public enum ShareLinkAccess
{
    /// <summary>
    /// Streaming the item the viewer started playing.
    /// </summary>
    Stream = 0,

    /// <summary>
    /// Downloading the item the viewer was granted.
    /// </summary>
    Download = 1
}
