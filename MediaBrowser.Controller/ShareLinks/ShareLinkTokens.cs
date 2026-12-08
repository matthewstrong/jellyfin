using System;
using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace MediaBrowser.Controller.ShareLinks;

/// <summary>
/// Helpers for share link and share viewer tokens.
/// </summary>
public static class ShareLinkTokens
{
    /// <summary>
    /// The prefix of viewer tokens. Viewer tokens are only accepted by the share link authentication scheme.
    /// </summary>
    public const string ViewerTokenPrefix = "jfshare_";

    private const int TokenBytes = 32;

    /// <summary>
    /// Gets a value indicating whether the token is a share viewer token.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns><c>true</c> if the token has the viewer token prefix.</returns>
    public static bool IsViewerToken(string? token)
        => token is not null && token.StartsWith(ViewerTokenPrefix, StringComparison.Ordinal);

    /// <summary>
    /// Creates a new random link token.
    /// </summary>
    /// <returns>A url safe token with 256 bits of entropy.</returns>
    public static string CreateLinkToken()
        => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    /// <summary>
    /// Creates a new random viewer token.
    /// </summary>
    /// <returns>A url safe, prefixed token with 256 bits of entropy.</returns>
    public static string CreateViewerToken()
        => ViewerTokenPrefix + Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(TokenBytes));

    /// <summary>
    /// Hashes a token for storage or lookup.
    /// </summary>
    /// <param name="token">The token.</param>
    /// <returns>The lowercase hex encoded SHA-256 hash of the token.</returns>
    public static string Hash(string token)
        => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
