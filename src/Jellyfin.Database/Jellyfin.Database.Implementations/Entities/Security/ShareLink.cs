using System;
using System.ComponentModel.DataAnnotations;

namespace Jellyfin.Database.Implementations.Entities.Security;

/// <summary>
/// An entity representing a public share link for a library item.
/// </summary>
/// <remarks>
/// A share link lets somebody without a Jellyfin account watch or listen to a single item, or to the
/// playable children of a folder item such as a series, season or album. Only a hash of the link token is stored.
/// </remarks>
public class ShareLink
{
    /// <summary>
    /// Initializes a new instance of the <see cref="ShareLink"/> class.
    /// </summary>
    /// <param name="userId">The id of the user that created the link.</param>
    /// <param name="itemId">The id of the shared item.</param>
    /// <param name="tokenHash">The hash of the link token.</param>
    public ShareLink(Guid userId, Guid itemId, string tokenHash)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        ItemId = itemId;
        TokenHash = tokenHash;
        DateCreated = DateTime.UtcNow;
        DateModified = DateCreated;
    }

    /// <summary>
    /// Gets the id.
    /// </summary>
    public Guid Id { get; private set; }

    /// <summary>
    /// Gets the id of the user that created the link.
    /// </summary>
    public Guid UserId { get; private set; }

    /// <summary>
    /// Gets or sets the user that created the link.
    /// </summary>
    public User? User { get; set; }

    /// <summary>
    /// Gets the id of the shared item.
    /// </summary>
    public Guid ItemId { get; private set; }

    /// <summary>
    /// Gets or sets the shared item.
    /// </summary>
    public BaseItemEntity? Item { get; set; }

    /// <summary>
    /// Gets or sets an optional label for the link.
    /// </summary>
    [MaxLength(128)]
    [StringLength(128)]
    public string? Name { get; set; }

    /// <summary>
    /// Gets or sets the hex encoded SHA-256 hash of the link token.
    /// </summary>
    [MaxLength(64)]
    [StringLength(64)]
    public string TokenHash { get; set; }

    /// <summary>
    /// Gets or sets the PHC formatted password hash, or <c>null</c> when the link has no password.
    /// </summary>
    [MaxLength(512)]
    [StringLength(512)]
    public string? PasswordHash { get; set; }

    /// <summary>
    /// Gets or sets the date the link was created.
    /// </summary>
    public DateTime DateCreated { get; set; }

    /// <summary>
    /// Gets or sets the date the link was last modified.
    /// </summary>
    public DateTime DateModified { get; set; }

    /// <summary>
    /// Gets or sets the date the link expires, or <c>null</c> when it never expires.
    /// </summary>
    public DateTime? DateExpires { get; set; }

    /// <summary>
    /// Gets or sets the date the link was last used to start playback.
    /// </summary>
    public DateTime? DateLastPlayed { get; set; }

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
    /// Gets or sets a value indicating whether recipients may download the original file.
    /// </summary>
    public bool AllowDownload { get; set; }
}
