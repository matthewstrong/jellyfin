using System;
using System.ComponentModel.DataAnnotations;

namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// The settings of a new or updated share link.
/// </summary>
public class ShareLinkSettingsDto
{
    /// <summary>
    /// Gets or sets an optional label for the link.
    /// </summary>
    [MaxLength(128)]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the date the link expires, or <c>null</c> for a link that never expires.
    /// </summary>
    public DateTime? DateExpires { get; set; }

    /// <summary>
    /// Gets or sets the password. When updating, <c>null</c> keeps the current password.
    /// </summary>
    [MaxLength(256)]
    public string? Password { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of plays, or <c>null</c> for no limit.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int? MaxPlays { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of concurrent viewers, or <c>null</c> for no limit.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int? MaxConcurrentViewers { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether recipients may download the original file.
    /// </summary>
    public bool AllowDownload { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether to remove the password. Only used when updating.
    /// </summary>
    public bool RemovePassword { get; set; }
}
