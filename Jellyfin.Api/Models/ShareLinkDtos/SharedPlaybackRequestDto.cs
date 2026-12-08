using MediaBrowser.Model.Dlna;

namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// A request for playback information of a shared item.
/// </summary>
public class SharedPlaybackRequestDto
{
    /// <summary>
    /// Gets or sets the device profile of the player.
    /// </summary>
    public required DeviceProfile DeviceProfile { get; set; }

    /// <summary>
    /// Gets or sets the max streaming bitrate.
    /// </summary>
    public int? MaxStreamingBitrate { get; set; }

    /// <summary>
    /// Gets or sets the start time in ticks.
    /// </summary>
    public long? StartTimeTicks { get; set; }

    /// <summary>
    /// Gets or sets the media source id.
    /// </summary>
    public string? MediaSourceId { get; set; }

    /// <summary>
    /// Gets or sets the audio stream index.
    /// </summary>
    public int? AudioStreamIndex { get; set; }

    /// <summary>
    /// Gets or sets the subtitle stream index.
    /// </summary>
    public int? SubtitleStreamIndex { get; set; }
}
