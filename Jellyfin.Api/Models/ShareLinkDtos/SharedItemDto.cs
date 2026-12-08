using System;
using System.Collections.Generic;
using Jellyfin.Data.Enums;

namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// The public details of a shared item. This only contains what a recipient needs to see, never file paths or user data.
/// </summary>
public class SharedItemDto
{
    /// <summary>
    /// Gets or sets the id.
    /// </summary>
    public Guid Id { get; set; }

    /// <summary>
    /// Gets or sets the name.
    /// </summary>
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the item kind.
    /// </summary>
    public BaseItemKind Type { get; set; }

    /// <summary>
    /// Gets or sets the media type.
    /// </summary>
    public MediaType MediaType { get; set; }

    /// <summary>
    /// Gets or sets the overview.
    /// </summary>
    public string? Overview { get; set; }

    /// <summary>
    /// Gets or sets the production year.
    /// </summary>
    public int? ProductionYear { get; set; }

    /// <summary>
    /// Gets or sets the run time in ticks.
    /// </summary>
    public long? RunTimeTicks { get; set; }

    /// <summary>
    /// Gets or sets the official rating.
    /// </summary>
    public string? OfficialRating { get; set; }

    /// <summary>
    /// Gets or sets the genres.
    /// </summary>
    public IReadOnlyList<string> Genres { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the episode or track number.
    /// </summary>
    public int? IndexNumber { get; set; }

    /// <summary>
    /// Gets or sets the season or disc number.
    /// </summary>
    public int? ParentIndexNumber { get; set; }

    /// <summary>
    /// Gets or sets the series name of an episode or season.
    /// </summary>
    public string? SeriesName { get; set; }

    /// <summary>
    /// Gets or sets the season name of an episode.
    /// </summary>
    public string? SeasonName { get; set; }

    /// <summary>
    /// Gets or sets the album name of a track.
    /// </summary>
    public string? Album { get; set; }

    /// <summary>
    /// Gets or sets the artists.
    /// </summary>
    public IReadOnlyList<string> Artists { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Gets or sets the id of the item holding the primary image.
    /// </summary>
    public Guid? PrimaryImageItemId { get; set; }

    /// <summary>
    /// Gets or sets the primary image tag.
    /// </summary>
    public string? PrimaryImageTag { get; set; }

    /// <summary>
    /// Gets or sets the id of the item holding the backdrop image.
    /// </summary>
    public Guid? BackdropImageItemId { get; set; }

    /// <summary>
    /// Gets or sets the backdrop image tag.
    /// </summary>
    public string? BackdropImageTag { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the item can be downloaded.
    /// </summary>
    public bool CanDownload { get; set; }
}
