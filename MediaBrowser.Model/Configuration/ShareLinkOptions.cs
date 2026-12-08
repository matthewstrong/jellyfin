namespace MediaBrowser.Model.Configuration;

/// <summary>
/// Server wide settings for public share links.
/// </summary>
public class ShareLinkOptions
{
    /// <summary>
    /// Gets or sets a value indicating whether users with the public sharing permission may create share links.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets the maximum lifetime of a share link in days. A value of 0 allows links that never expire.
    /// </summary>
    public int MaxLifetimeDays { get; set; } = 30;

    /// <summary>
    /// Gets or sets a value indicating whether every share link must be protected by a password.
    /// </summary>
    public bool RequirePassword { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether share links may allow downloads.
    /// Users also need the content downloading permission to create such links.
    /// </summary>
    public bool AllowDownloads { get; set; } = true;
}
