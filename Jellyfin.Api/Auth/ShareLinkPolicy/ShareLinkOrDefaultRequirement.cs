using Jellyfin.Api.Auth.DefaultAuthorizationPolicy;
using Jellyfin.Database.Implementations.Enums;

namespace Jellyfin.Api.Auth.ShareLinkPolicy;

/// <summary>
/// Requires either a regular authorized user, or a share link viewer accessing the item it was granted.
/// </summary>
public class ShareLinkOrDefaultRequirement : DefaultAuthorizationRequirement
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ShareLinkOrDefaultRequirement"/> class.
    /// </summary>
    /// <param name="access">The access a share link viewer needs.</param>
    /// <param name="requiredPermission">The permission a regular user needs, if any.</param>
    public ShareLinkOrDefaultRequirement(ShareLinkAccess access, PermissionKind? requiredPermission = null)
    {
        Access = access;
        RequiredPermission = requiredPermission;
    }

    /// <summary>
    /// Gets the access a share link viewer needs.
    /// </summary>
    public ShareLinkAccess Access { get; }

    /// <summary>
    /// Gets the permission a regular user needs, if any.
    /// </summary>
    public PermissionKind? RequiredPermission { get; }
}
