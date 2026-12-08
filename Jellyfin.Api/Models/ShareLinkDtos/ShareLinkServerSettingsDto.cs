namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// What the current user may do with share links on this server.
/// </summary>
public class ShareLinkServerSettingsDto
{
    /// <summary>
    /// Gets or sets a value indicating whether share links are enabled on the server.
    /// </summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the current user may create share links.
    /// </summary>
    public bool CanCreate { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the current user may create links that allow downloads.
    /// </summary>
    public bool CanAllowDownload { get; set; }

    /// <summary>
    /// Gets or sets the maximum lifetime of a link in days, or 0 if links may never expire.
    /// </summary>
    public int MaxLifetimeDays { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether every link must have a password.
    /// </summary>
    public bool RequirePassword { get; set; }
}
