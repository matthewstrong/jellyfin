using System;
using System.Globalization;
using System.Threading.Tasks;
using Jellyfin.Api.Extensions;
using Jellyfin.Data;
using Jellyfin.Extensions;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.ShareLinks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace Jellyfin.Api.Auth.ShareLinkPolicy;

/// <summary>
/// Handles <see cref="ShareLinkOrDefaultRequirement"/>.
/// </summary>
/// <remarks>
/// Regular users get the same checks as the default policy, which <see cref="DefaultAuthorizationPolicy.DefaultAuthorizationHandler"/>
/// performs for this requirement too. Share link viewers may only access the item named by the <c>itemId</c> route value,
/// and only while the share link grants them that item.
/// </remarks>
public class ShareLinkOrDefaultHandler : AuthorizationHandler<ShareLinkOrDefaultRequirement>
{
    private readonly IUserManager _userManager;
    private readonly IShareLinkManager _shareLinkManager;
    private readonly IHttpContextAccessor _httpContextAccessor;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShareLinkOrDefaultHandler"/> class.
    /// </summary>
    /// <param name="userManager">The user manager.</param>
    /// <param name="shareLinkManager">The share link manager.</param>
    /// <param name="httpContextAccessor">The http context accessor.</param>
    public ShareLinkOrDefaultHandler(
        IUserManager userManager,
        IShareLinkManager shareLinkManager,
        IHttpContextAccessor httpContextAccessor)
    {
        _userManager = userManager;
        _shareLinkManager = shareLinkManager;
        _httpContextAccessor = httpContextAccessor;
    }

    /// <inheritdoc />
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, ShareLinkOrDefaultRequirement requirement)
    {
        if (context.User.IsShareLinkViewer())
        {
            var httpContext = _httpContextAccessor.HttpContext;
            if (httpContext?.Items[ShareLinkAuthenticationHandler.ViewerContextKey] is ShareLinkViewerContext viewerContext
                && Guid.TryParse(httpContext.GetRouteValue("itemId") as string, CultureInfo.InvariantCulture, out var itemId)
                && _shareLinkManager.AuthorizeMediaRequest(viewerContext, itemId, requirement.Access == ShareLinkAccess.Download))
            {
                context.Succeed(requirement);
            }

            return Task.CompletedTask;
        }

        if (context.User.GetIsApiKey())
        {
            context.Succeed(requirement);
            return Task.CompletedTask;
        }

        var userId = context.User.GetUserId();
        if (userId.IsEmpty())
        {
            return Task.CompletedTask;
        }

        var user = _userManager.GetUserById(userId) ?? throw new ResourceNotFoundException();
        if (requirement.RequiredPermission is null || user.HasPermission(requirement.RequiredPermission.Value))
        {
            context.Succeed(requirement);
        }

        return Task.CompletedTask;
    }
}
