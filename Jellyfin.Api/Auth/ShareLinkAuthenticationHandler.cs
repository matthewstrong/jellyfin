using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Jellyfin.Api.Constants;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.ShareLinks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jellyfin.Api.Auth;

/// <summary>
/// Authenticates anonymous share link viewers by their viewer token.
/// </summary>
/// <remarks>
/// This scheme is only part of the policies that share link viewers may use, so a viewer token never authenticates
/// a request to any other endpoint.
/// </remarks>
public class ShareLinkAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    /// <summary>
    /// The <see cref="Microsoft.AspNetCore.Http.HttpContext.Items"/> key of the validated <see cref="ShareLinkViewerContext"/>.
    /// </summary>
    public const string ViewerContextKey = "ShareLinkViewerContext";

    private readonly IAuthorizationContext _authorizationContext;
    private readonly IShareLinkManager _shareLinkManager;
    private readonly IServerApplicationHost _serverApplicationHost;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShareLinkAuthenticationHandler"/> class.
    /// </summary>
    /// <param name="authorizationContext">The authorization context.</param>
    /// <param name="shareLinkManager">The share link manager.</param>
    /// <param name="serverApplicationHost">The server application host.</param>
    /// <param name="options">Options monitor.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="encoder">The url encoder.</param>
    public ShareLinkAuthenticationHandler(
        IAuthorizationContext authorizationContext,
        IShareLinkManager shareLinkManager,
        IServerApplicationHost serverApplicationHost,
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
        _authorizationContext = authorizationContext;
        _shareLinkManager = shareLinkManager;
        _serverApplicationHost = serverApplicationHost;
    }

    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var authorizationInfo = await _authorizationContext.GetAuthorizationInfo(Context).ConfigureAwait(false);
        var token = authorizationInfo.Token;
        if (!ShareLinkTokens.IsViewerToken(token))
        {
            return AuthenticateResult.NoResult();
        }

        var (status, viewerContext) = await _shareLinkManager
            .ValidateViewerAsync(token!, Context.GetNormalizedRemoteIP())
            .ConfigureAwait(false);
        if (viewerContext is null)
        {
            return AuthenticateResult.Fail(status.ToString());
        }

        Context.Items[ViewerContextKey] = viewerContext;

        var viewer = viewerContext.Viewer;
        var claims = new[]
        {
            new Claim(ClaimTypes.Name, string.Empty),
            new Claim(ClaimTypes.Role, UserRoles.Guest),
            new Claim(InternalClaimTypes.ShareLinkId, viewer.ShareLinkId.ToString("N", CultureInfo.InvariantCulture)),
            new Claim(InternalClaimTypes.ShareLinkViewerId, viewer.Id),
            new Claim(InternalClaimTypes.ShareLinkOwnerId, viewer.OwnerId.ToString("N", CultureInfo.InvariantCulture)),
            new Claim(InternalClaimTypes.DeviceId, viewer.DeviceId),
            new Claim(InternalClaimTypes.Device, "Share link"),
            new Claim(InternalClaimTypes.Client, "Jellyfin Share"),
            new Claim(InternalClaimTypes.Version, _serverApplicationHost.ApplicationVersionString),
            new Claim(InternalClaimTypes.Token, token!),
            new Claim(InternalClaimTypes.IsApiKey, bool.FalseString)
        };

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}
