using System;
using System.Collections.Generic;

namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// Playback information for a shared item.
/// </summary>
public class SharedPlaybackInfoDto
{
    /// <summary>
    /// Gets or sets the play session id.
    /// </summary>
    public required string PlaySessionId { get; set; }

    /// <summary>
    /// Gets or sets the media source id.
    /// </summary>
    public required string MediaSourceId { get; set; }

    /// <summary>
    /// Gets or sets the relative url of the HLS stream. It already contains the viewer token.
    /// </summary>
    public required string StreamUrl { get; set; }

    /// <summary>
    /// Gets or sets the run time in ticks.
    /// </summary>
    public long? RunTimeTicks { get; set; }

    /// <summary>
    /// Gets or sets the audio stream index being played.
    /// </summary>
    public int? AudioStreamIndex { get; set; }

    /// <summary>
    /// Gets or sets the subtitle stream index burnt into the video, if any.
    /// </summary>
    public int? SubtitleStreamIndex { get; set; }

    /// <summary>
    /// Gets or sets the audio streams.
    /// </summary>
    public IReadOnlyList<SharedMediaStreamDto> AudioStreams { get; set; } = Array.Empty<SharedMediaStreamDto>();

    /// <summary>
    /// Gets or sets the subtitle streams.
    /// </summary>
    public IReadOnlyList<SharedMediaStreamDto> SubtitleStreams { get; set; } = Array.Empty<SharedMediaStreamDto>();
}
