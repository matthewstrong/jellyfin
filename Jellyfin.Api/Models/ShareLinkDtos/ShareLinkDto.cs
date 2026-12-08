using System;
using Jellyfin.Data.Enums;

namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// A share link as seen by its owner or an administrator.
/// </summary>
public class ShareLinkDto
{
    /// <summary>
    /// Gets or sets the id.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the optional label.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the id of the user that created the link.
    /// </summary>
    public Guid UserId { get; set; }

    /// <summary>
    /// Gets or sets the name of the user that created the link.
    /// </summary>
    public string? UserName { get; set; }

    /// <summary>
    /// Gets or sets the id of the shared item.
    /// </summary>
    public Guid ItemId { get; set; }

    /// <summary>
    /// Gets or sets the name of the shared item.
    /// </summary>
    public string? ItemName { get; set; }

    /// <summary>
    /// Gets or sets the kind of the shared item.
    /// </summary>
    public BaseItemKind? ItemType { get; set; }

    /// <summary>
    /// Gets or sets the date the link was created.
    /// </summary>
    public DateTime DateCreated { get; set; }

    /// <summary>
    /// Gets or sets the date the link expires, or <c>null</c> if it never expires.
    /// </summary>
    public DateTime? DateExpires { get; set; }

    /// <summary>
    /// Gets or sets the date the link was last used to start playback.
    /// </summary>
    public DateTime? DateLastPlayed { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the link has a password.
    /// </summary>
    public bool HasPassword { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of plays, or <c>null</c> for no limit.
    /// </summary>
    public int? MaxPlays { get; set; }

    /// <summary>
    /// Gets or sets the number of plays so far.
    /// </summary>
    public int PlayCount { get; set; }

    /// <summary>
    /// Gets or sets the maximum number of concurrent viewers, or <c>null</c> for no limit.
    /// </summary>
    public int? MaxConcurrentViewers { get; set; }

    /// <summary>
    /// Gets or sets the number of viewers playing right now.
    /// </summary>
    public int ActiveViewers { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether recipients may download the original file.
    /// </summary>
    public bool AllowDownload { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the link has expired.
    /// </summary>
    public bool IsExpired { get; set; }
}
