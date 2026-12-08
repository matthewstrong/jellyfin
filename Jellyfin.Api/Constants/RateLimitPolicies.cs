namespace Jellyfin.Api.Constants;

/// <summary>
/// Rate limiting policy names.
/// </summary>
public static class RateLimitPolicies
{
    /// <summary>
    /// Limits how often a client may try to redeem share links.
    /// </summary>
    public const string ShareLinkRedeem = "ShareLinkRedeem";
}
