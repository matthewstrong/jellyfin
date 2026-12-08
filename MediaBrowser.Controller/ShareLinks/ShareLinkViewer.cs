using System;
using System.Net;

namespace MediaBrowser.Controller.ShareLinks;

/// <summary>
/// An anonymous viewer that redeemed a share link.
/// </summary>
/// <remarks>
/// Viewers only live in memory. A server restart ends every viewer session and recipients redeem the link again.
/// </remarks>
public sealed class ShareLinkViewer
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ShareLinkViewer"/> class.
    /// </summary>
    /// <param name="shareLinkId">The share link id.</param>
    /// <param name="ownerId">The id of the user that created the share link.</param>
    /// <param name="remoteAddress">The remote address of the viewer.</param>
    /// <param name="dateCreated">The date the viewer redeemed the link, in UTC.</param>
    public ShareLinkViewer(Guid shareLinkId, Guid ownerId, IPAddress remoteAddress, DateTime dateCreated)
    {
        Id = Guid.NewGuid().ToString("N", System.Globalization.CultureInfo.InvariantCulture);
        ShareLinkId = shareLinkId;
        OwnerId = ownerId;
        RemoteAddress = remoteAddress;
        DateCreated = dateCreated;
        DateLastActivity = DateCreated;
    }

    /// <summary>
    /// Gets the viewer id.
    /// </summary>
    public string Id { get; }

    /// <summary>
    /// Gets the device id used for transcoding jobs started by this viewer.
    /// </summary>
    public string DeviceId => "jfshare-" + Id;

    /// <summary>
    /// Gets the share link id.
    /// </summary>
    public Guid ShareLinkId { get; }

    /// <summary>
    /// Gets the id of the user that created the share link.
    /// </summary>
    public Guid OwnerId { get; }

    /// <summary>
    /// Gets the remote address the link was redeemed from.
    /// </summary>
    public IPAddress RemoteAddress { get; }

    /// <summary>
    /// Gets the date the viewer redeemed the link.
    /// </summary>
    public DateTime DateCreated { get; }

    /// <summary>
    /// Gets or sets the date of the last request made by the viewer.
    /// </summary>
    public DateTime DateLastActivity { get; set; }

    /// <summary>
    /// Gets or sets the item the viewer is currently allowed to stream.
    /// </summary>
    public Guid? PlayingItemId { get; set; }

    /// <summary>
    /// Gets or sets the date of the last playback heartbeat.
    /// </summary>
    public DateTime? DateLastHeartbeat { get; set; }

    /// <summary>
    /// Gets or sets the item the viewer is currently allowed to download.
    /// </summary>
    public Guid? DownloadItemId { get; set; }
}
