using System.ComponentModel.DataAnnotations;

namespace Jellyfin.Api.Models.ShareLinkDtos;

/// <summary>
/// A request to redeem a share link.
/// </summary>
public class RedeemShareLinkDto
{
    /// <summary>
    /// Gets or sets the link token.
    /// </summary>
    [Required]
    [MaxLength(128)]
    public required string Token { get; set; }

    /// <summary>
    /// Gets or sets the password, if the link has one.
    /// </summary>
    [MaxLength(256)]
    public string? Password { get; set; }
}
