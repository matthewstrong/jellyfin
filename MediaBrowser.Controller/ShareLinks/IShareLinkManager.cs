using System;
using System.Collections.Generic;
using System.Net;
using System.Threading.Tasks;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Entities.Security;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Model.ShareLinks;

namespace MediaBrowser.Controller.ShareLinks;

/// <summary>
/// Manages public share links and the anonymous viewers that use them.
/// </summary>
public interface IShareLinkManager
{
    /// <summary>
    /// Gets a value indicating whether the user may create share links.
    /// </summary>
    /// <param name="user">The user.</param>
    /// <returns><c>true</c> if sharing is enabled on the server and the user has the public sharing permission.</returns>
    bool CanCreate(User user);

    /// <summary>
    /// Gets a value indicating whether the item can be shared at all.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns><c>true</c> for playable items, series, seasons and music albums.</returns>
    bool IsShareable(BaseItem item);

    /// <summary>
    /// Creates a share link.
    /// </summary>
    /// <param name="user">The user creating the link.</param>
    /// <param name="item">The item to share.</param>
    /// <param name="options">The link settings.</param>
    /// <returns>The new share link and its token. The token is not stored and cannot be retrieved later.</returns>
    /// <exception cref="ArgumentException">The settings are not allowed by the server settings.</exception>
    /// <exception cref="UnauthorizedAccessException">The user may not share the item.</exception>
    Task<(ShareLink ShareLink, string Token)> CreateAsync(User user, BaseItem item, ShareLinkCreateOptions options);

    /// <summary>
    /// Gets a share link.
    /// </summary>
    /// <param name="id">The share link id.</param>
    /// <returns>The share link, or <c>null</c> if it does not exist.</returns>
    Task<ShareLink?> GetAsync(Guid id);

    /// <summary>
    /// Gets share links.
    /// </summary>
    /// <param name="userId">The id of the user that created the links, or <c>null</c> for the links of every user.</param>
    /// <returns>The share links, newest first.</returns>
    Task<IReadOnlyList<ShareLink>> GetAllAsync(Guid? userId);

    /// <summary>
    /// Updates the settings of a share link.
    /// </summary>
    /// <param name="shareLink">The share link.</param>
    /// <param name="options">The new settings.</param>
    /// <returns>The updated share link.</returns>
    /// <exception cref="ArgumentException">The settings are not allowed by the server settings.</exception>
    Task<ShareLink> UpdateAsync(ShareLink shareLink, ShareLinkUpdateOptions options);

    /// <summary>
    /// Replaces the token of a share link. The old link stops working and its viewers are disconnected.
    /// </summary>
    /// <param name="shareLink">The share link.</param>
    /// <returns>The new token.</returns>
    Task<string> RegenerateTokenAsync(ShareLink shareLink);

    /// <summary>
    /// Deletes a share link and disconnects its viewers.
    /// </summary>
    /// <param name="shareLink">The share link.</param>
    /// <returns>A task representing the deletion.</returns>
    Task DeleteAsync(ShareLink shareLink);

    /// <summary>
    /// Deletes share links that expired more than the given time ago.
    /// </summary>
    /// <param name="retention">How long to keep expired links.</param>
    /// <returns>The number of deleted links.</returns>
    Task<int> DeleteExpiredAsync(TimeSpan retention);

    /// <summary>
    /// Gets the number of viewers currently playing from a share link.
    /// </summary>
    /// <param name="shareLinkId">The share link id.</param>
    /// <returns>The number of active viewers.</returns>
    int GetActiveViewerCount(Guid shareLinkId);

    /// <summary>
    /// Redeems a share link, creating a new anonymous viewer.
    /// </summary>
    /// <param name="token">The link token.</param>
    /// <param name="password">The password, if the link has one.</param>
    /// <param name="remoteAddress">The remote address of the viewer.</param>
    /// <returns>The result.</returns>
    Task<ShareLinkRedeemResult> RedeemAsync(string token, string? password, IPAddress remoteAddress);

    /// <summary>
    /// Validates a viewer token and returns the viewer with its share link and owner.
    /// </summary>
    /// <param name="viewerToken">The viewer token.</param>
    /// <param name="remoteAddress">The remote address of the request.</param>
    /// <returns>The status and, on success, the viewer context.</returns>
    Task<(ShareLinkAccessStatus Status, ShareLinkViewerContext? Context)> ValidateViewerAsync(string viewerToken, IPAddress remoteAddress);

    /// <summary>
    /// Gets the items a viewer may play.
    /// </summary>
    /// <param name="context">The viewer context.</param>
    /// <returns>The shared item, or for a series, season or album its playable children.</returns>
    IReadOnlyList<BaseItem> GetPlayableItems(ShareLinkViewerContext context);

    /// <summary>
    /// Gets an item if it is part of the share.
    /// </summary>
    /// <param name="context">The viewer context.</param>
    /// <param name="itemId">The item id.</param>
    /// <returns>The item, or <c>null</c> if it is not part of the share.</returns>
    BaseItem? GetSharedItem(ShareLinkViewerContext context, Guid itemId);

    /// <summary>
    /// Starts playing or downloading an item, counting a play against the link limits.
    /// </summary>
    /// <param name="context">The viewer context.</param>
    /// <param name="item">The item, which must be part of the share.</param>
    /// <param name="download">Whether the viewer wants to download the item instead of streaming it.</param>
    /// <returns>The status.</returns>
    Task<ShareLinkAccessStatus> StartPlaybackAsync(ShareLinkViewerContext context, BaseItem item, bool download);

    /// <summary>
    /// Records a playback heartbeat, keeping the viewer counted as active.
    /// </summary>
    /// <param name="context">The viewer context.</param>
    /// <returns><c>true</c> if the viewer is still allowed to play.</returns>
    bool Heartbeat(ShareLinkViewerContext context);

    /// <summary>
    /// Stops playback for a viewer, freeing its viewer slot and stopping its transcodes.
    /// </summary>
    /// <param name="context">The viewer context.</param>
    /// <returns>A task representing the operation.</returns>
    Task StopPlaybackAsync(ShareLinkViewerContext context);

    /// <summary>
    /// Checks whether a viewer may stream or download an item right now and records the activity.
    /// </summary>
    /// <param name="context">The viewer context.</param>
    /// <param name="itemId">The requested item id.</param>
    /// <param name="download">Whether the request is a download.</param>
    /// <returns><c>true</c> if the request is allowed.</returns>
    bool AuthorizeMediaRequest(ShareLinkViewerContext context, Guid itemId, bool download);
}
