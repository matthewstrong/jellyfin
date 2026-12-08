using System;
using System.Collections.Generic;

namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// The content of a share link as seen by a recipient.
/// </summary>
public class SharedContentDto
{
    /// <summary>
    /// Gets or sets the optional label of the link.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the name of the user that shared the content.
    /// </summary>
    public string? SharedBy { get; set; }

    /// <summary>
    /// Gets or sets the date the link expires, or <c>null</c> if it never expires.
    /// </summary>
    public DateTime? DateExpires { get; set; }

    /// <summary>
    /// Gets or sets the number of plays left, or <c>null</c> for no limit.
    /// </summary>
    public int? PlaysRemaining { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the recipient may download the original files.
    /// </summary>
    public bool AllowDownload { get; set; }

    /// <summary>
    /// Gets or sets the shared item.
    /// </summary>
    public required SharedItemDto Item { get; set; }

    /// <summary>
    /// Gets or sets the playable items: the shared item itself, or the episodes or tracks of a shared series, season or album.
    /// </summary>
    public IReadOnlyList<SharedItemDto> Items { get; set; } = Array.Empty<SharedItemDto>();
}
