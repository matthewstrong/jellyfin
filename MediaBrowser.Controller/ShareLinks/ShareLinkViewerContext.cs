using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Entities.Security;

namespace MediaBrowser.Controller.ShareLinks;

/// <summary>
/// A validated share link viewer together with its share link and the owner of the link.
/// </summary>
/// <param name="Viewer">The viewer.</param>
/// <param name="ShareLink">The share link.</param>
/// <param name="Owner">The user that created the share link.</param>
public sealed record ShareLinkViewerContext(ShareLinkViewer Viewer, ShareLink ShareLink, User Owner);
