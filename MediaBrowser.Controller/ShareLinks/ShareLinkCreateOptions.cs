using System;

namespace MediaBrowser.Controller.ShareLinks;

/// <summary>
/// Settings for a new or updated share link.
/// </summary>
public class ShareLinkCreateOptions
{
    /// <summary>
    /// Gets or sets an optional label.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the expiry date, or <c>null</c> for a link that never expires.
    /// </summary>
    public DateTime? DateExpires { get; set; }

    /// <summary>
    /// Gets or sets the password, or <c>null</c> for no password.
    /// </summary>
    public string? Password { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of plays, or <c>null</c> for no limit.
    /// </summary>
    public int? MaxPlays { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of concurrent viewers, or <c>null</c> for no limit.
    /// </summary>
    public int? MaxConcurrentViewers { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether recipients may download the original file.
    /// </summary>
    public bool AllowDownload { get; set; }
}
