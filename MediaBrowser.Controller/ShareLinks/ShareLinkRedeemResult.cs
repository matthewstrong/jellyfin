using Jellyfin.Database.Implementations.Entities.Security;
using MediaBrowser.Model.ShareLinks;

namespace MediaBrowser.Controller.ShareLinks;

/// <summary>
/// The result of redeeming a share link.
/// </summary>
/// <param name="Status">The access status.</param>
/// <param name="ShareLink">The share link, when the token matched one.</param>
/// <param name="Viewer">The new viewer, when access was granted.</param>
/// <param name="ViewerToken">The viewer token, when access was granted.</param>
public sealed record ShareLinkRedeemResult(
    ShareLinkAccessStatus Status,
    ShareLink? ShareLink = null,
    ShareLinkViewer? Viewer = null,
    string? ViewerToken = null);
