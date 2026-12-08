using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Threading.Tasks;
using Jellyfin.Api.Constants;
using Jellyfin.Api.Extensions;
using Jellyfin.Api.Helpers;
using Jellyfin.Api.Models.ShareLinkDtos;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Entities.Security;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Common.Api;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Drawing;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.ShareLinks;
using MediaBrowser.Model.Dlna;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.ShareLinks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Jellyfin.Api.Controllers;

/// <summary>
/// Public share links: links that let somebody without an account watch or listen to an item.
/// </summary>
/// <remarks>
/// Owners manage their links with their normal access token. Recipients redeem a link anonymously, which returns a
/// short lived viewer token that only the <c>ShareLinks/Viewer</c> endpoints and the streams of the item being played accept.
/// </remarks>
[Route("")]
public class ShareLinksController : BaseJellyfinApiController
{
    private readonly IShareLinkManager _shareLinkManager;
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly IImageProcessor _imageProcessor;
    private readonly IServerConfigurationManager _configurationManager;
    private readonly MediaInfoHelper _mediaInfoHelper;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShareLinksController"/> class.
    /// </summary>
    /// <param name="shareLinkManager">The share link manager.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="imageProcessor">The image processor.</param>
    /// <param name="configurationManager">The server configuration manager.</param>
    /// <param name="mediaInfoHelper">The media info helper.</param>
    public ShareLinksController(
        IShareLinkManager shareLinkManager,
        IUserManager userManager,
        ILibraryManager libraryManager,
        IImageProcessor imageProcessor,
        IServerConfigurationManager configurationManager,
        MediaInfoHelper mediaInfoHelper)
    {
        _shareLinkManager = shareLinkManager;
        _userManager = userManager;
        _libraryManager = libraryManager;
        _imageProcessor = imageProcessor;
        _configurationManager = configurationManager;
        _mediaInfoHelper = mediaInfoHelper;
    }

    /// <summary>
    /// Gets what the current user may do with share links.
    /// </summary>
    /// <response code="200">Share link settings returned.</response>
    /// <returns>The share link settings.</returns>
    [HttpGet("ShareLinks/Settings")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public ActionResult<ShareLinkServerSettingsDto> GetShareLinkSettings()
    {
        var user = GetCurrentUser();
        var options = _configurationManager.Configuration.ShareLinkOptions;
        var canCreate = user is not null && _shareLinkManager.CanCreate(user);
        return new ShareLinkServerSettingsDto
        {
            Enabled = options.Enabled,
            CanCreate = canCreate,
            CanAllowDownload = canCreate && options.AllowDownloads && user!.HasPermission(PermissionKind.EnableContentDownloading),
            MaxLifetimeDays = options.MaxLifetimeDays,
            RequirePassword = options.RequirePassword
        };
    }

    /// <summary>
    /// Creates a share link for an item.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="settings">The link settings.</param>
    /// <response code="200">Share link created. The token is only returned now.</response>
    /// <response code="400">The settings are not allowed on this server or the item cannot be shared.</response>
    /// <response code="403">The user may not share this item.</response>
    /// <response code="404">Item not found.</response>
    /// <returns>The share link and its token.</returns>
    [HttpPost("Items/{itemId}/ShareLinks")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ShareLinkTokenDto>> CreateShareLink(
        [FromRoute, Required] Guid itemId,
        [FromBody, Required] ShareLinkSettingsDto settings)
    {
        var user = GetCurrentUser();
        if (user is null)
        {
            return Forbid();
        }

        var item = _libraryManager.GetItemById<BaseItem>(itemId, user);
        if (item is null)
        {
            return NotFound();
        }

        if (!_shareLinkManager.CanCreate(user))
        {
            return Forbid();
        }

        try
        {
            var (shareLink, token) = await _shareLinkManager.CreateAsync(user, item, ToCreateOptions(settings)).ConfigureAwait(false);
            return new ShareLinkTokenDto { ShareLink = ToDto(shareLink), Token = token };
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// Gets share links.
    /// </summary>
    /// <param name="userId">Optional. Only return the links of this user. Administrators get the links of every user when omitted;
    /// other users always get their own links.</param>
    /// <response code="200">Share links returned.</response>
    /// <returns>The share links, newest first.</returns>
    [HttpGet("ShareLinks")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<ShareLinkDto>>> GetShareLinks([FromQuery] Guid? userId)
    {
        if (!User.IsInRole(UserRoles.Administrator))
        {
            userId = User.GetUserId();
        }

        var shareLinks = await _shareLinkManager.GetAllAsync(userId).ConfigureAwait(false);
        return Ok(shareLinks.Select(ToDto));
    }

    /// <summary>
    /// Gets a share link.
    /// </summary>
    /// <param name="shareLinkId">The share link id.</param>
    /// <response code="200">Share link returned.</response>
    /// <response code="404">Share link not found.</response>
    /// <returns>The share link.</returns>
    [HttpGet("ShareLinks/{shareLinkId}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ShareLinkDto>> GetShareLink([FromRoute, Required] Guid shareLinkId)
    {
        var shareLink = await GetManageableShareLinkAsync(shareLinkId).ConfigureAwait(false);
        return shareLink is null ? NotFound() : ToDto(shareLink);
    }

    /// <summary>
    /// Updates a share link.
    /// </summary>
    /// <param name="shareLinkId">The share link id.</param>
    /// <param name="settings">The new settings. Every setting is replaced, except the password which is kept unless
    /// a new one is given or <see cref="ShareLinkSettingsDto.RemovePassword"/> is set.</param>
    /// <response code="200">Share link updated.</response>
    /// <response code="400">The settings are not allowed on this server.</response>
    /// <response code="404">Share link not found.</response>
    /// <returns>The updated share link.</returns>
    [HttpPost("ShareLinks/{shareLinkId}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ShareLinkDto>> UpdateShareLink(
        [FromRoute, Required] Guid shareLinkId,
        [FromBody, Required] ShareLinkSettingsDto settings)
    {
        var shareLink = await GetManageableShareLinkAsync(shareLinkId).ConfigureAwait(false);
        if (shareLink is null)
        {
            return NotFound();
        }

        var options = new ShareLinkUpdateOptions
        {
            Name = settings.Name,
            DateExpires = settings.DateExpires,
            Password = settings.Password,
            RemovePassword = settings.RemovePassword,
            MaxPlays = settings.MaxPlays,
            MaxConcurrentViewers = settings.MaxConcurrentViewers,
            AllowDownload = settings.AllowDownload
        };

        try
        {
            return ToDto(await _shareLinkManager.UpdateAsync(shareLink, options).ConfigureAwait(false));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
    }

    /// <summary>
    /// Replaces the token of a share link. The old link stops working and its viewers are disconnected.
    /// </summary>
    /// <param name="shareLinkId">The share link id.</param>
    /// <response code="200">New token created.</response>
    /// <response code="404">Share link not found.</response>
    /// <returns>The share link and its new token.</returns>
    [HttpPost("ShareLinks/{shareLinkId}/Token")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ShareLinkTokenDto>> RegenerateShareLinkToken([FromRoute, Required] Guid shareLinkId)
    {
        var shareLink = await GetManageableShareLinkAsync(shareLinkId).ConfigureAwait(false);
        if (shareLink is null)
        {
            return NotFound();
        }

        var token = await _shareLinkManager.RegenerateTokenAsync(shareLink).ConfigureAwait(false);
        return new ShareLinkTokenDto { ShareLink = ToDto(shareLink), Token = token };
    }

    /// <summary>
    /// Deletes a share link and disconnects its viewers.
    /// </summary>
    /// <param name="shareLinkId">The share link id.</param>
    /// <response code="204">Share link deleted.</response>
    /// <response code="404">Share link not found.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpDelete("ShareLinks/{shareLinkId}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteShareLink([FromRoute, Required] Guid shareLinkId)
    {
        var shareLink = await GetManageableShareLinkAsync(shareLinkId).ConfigureAwait(false);
        if (shareLink is null)
        {
            return NotFound();
        }

        await _shareLinkManager.DeleteAsync(shareLink).ConfigureAwait(false);
        return NoContent();
    }

    /// <summary>
    /// Redeems a share link. No authentication is needed.
    /// </summary>
    /// <param name="request">The link token and password.</param>
    /// <response code="200">Share link redeemed.</response>
    /// <response code="401">The link needs a password, or the password is wrong.</response>
    /// <response code="403">The link cannot be used right now.</response>
    /// <response code="404">The link does not exist.</response>
    /// <response code="410">The link expired or used all of its plays.</response>
    /// <response code="429">Too many attempts.</response>
    /// <returns>A viewer token and the shared content.</returns>
    [HttpPost("ShareLinks/Redeem")]
    [EnableRateLimiting(RateLimitPolicies.ShareLinkRedeem)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status410Gone)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status429TooManyRequests)]
    public async Task<ActionResult<ShareLinkViewerSessionDto>> RedeemShareLink([FromBody, Required] RedeemShareLinkDto request)
    {
        var result = await _shareLinkManager
            .RedeemAsync(request.Token, request.Password, HttpContext.GetNormalizedRemoteIP())
            .ConfigureAwait(false);

        if (result.Status != ShareLinkAccessStatus.Success)
        {
            return Error(result.Status);
        }

        var (status, context) = await _shareLinkManager
            .ValidateViewerAsync(result.ViewerToken!, HttpContext.GetNormalizedRemoteIP())
            .ConfigureAwait(false);
        if (context is null)
        {
            return Error(status);
        }

        var content = GetSharedContent(context);
        if (content is null)
        {
            return Error(ShareLinkAccessStatus.Unavailable);
        }

        return new ShareLinkViewerSessionDto { ViewerToken = result.ViewerToken!, Content = content };
    }

    /// <summary>
    /// Gets the content shared with the current viewer.
    /// </summary>
    /// <response code="200">Shared content returned.</response>
    /// <response code="403">The link can no longer be used.</response>
    /// <returns>The shared content.</returns>
    [HttpGet("ShareLinks/Viewer")]
    [Authorize(Policy = Policies.ShareLinkViewer)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status403Forbidden)]
    public ActionResult<SharedContentDto> GetSharedContent()
    {
        var content = GetSharedContent(GetViewerContext());
        return content is null ? Error(ShareLinkAccessStatus.Unavailable) : content;
    }

    /// <summary>
    /// Starts playing or downloading a shared item. This counts a play against the limits of the link.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="request">Whether to download instead of stream.</param>
    /// <response code="204">Playback may start.</response>
    /// <response code="403">The item is not part of the share, or the viewer limit is reached.</response>
    /// <response code="410">The link expired or used all of its plays.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpPost("ShareLinks/Viewer/Items/{itemId}/Play")]
    [Authorize(Policy = Policies.ShareLinkViewer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status410Gone)]
    public async Task<ActionResult> StartSharedPlayback(
        [FromRoute, Required] Guid itemId,
        [FromBody] StartSharedPlaybackDto? request)
    {
        var context = GetViewerContext();
        var item = _shareLinkManager.GetSharedItem(context, itemId);
        if (item is null)
        {
            return Error(ShareLinkAccessStatus.Forbidden);
        }

        var status = await _shareLinkManager.StartPlaybackAsync(context, item, request?.Download ?? false).ConfigureAwait(false);
        return status == ShareLinkAccessStatus.Success ? NoContent() : Error(status);
    }

    /// <summary>
    /// Gets playback information for a shared item. Call <see cref="StartSharedPlayback"/> first.
    /// </summary>
    /// <param name="itemId">The item id.</param>
    /// <param name="request">The player capabilities and track selection.</param>
    /// <response code="200">Playback information returned.</response>
    /// <response code="403">The item is not part of the share.</response>
    /// <response code="409">The item cannot be streamed to this player.</response>
    /// <returns>The playback information.</returns>
    [HttpPost("ShareLinks/Viewer/Items/{itemId}/PlaybackInfo")]
    [Authorize(Policy = Policies.ShareLinkViewer)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ShareLinkErrorDto), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<SharedPlaybackInfoDto>> GetSharedPlaybackInfo(
        [FromRoute, Required] Guid itemId,
        [FromBody, Required] SharedPlaybackRequestDto request)
    {
        var context = GetViewerContext();
        var item = _shareLinkManager.GetSharedItem(context, itemId);
        if (item is null)
        {
            return Error(ShareLinkAccessStatus.Forbidden);
        }

        var info = await _mediaInfoHelper.GetPlaybackInfo(item, context.Owner, Request, request.MediaSourceId).ConfigureAwait(false);
        if (info.ErrorCode is not null || info.PlaySessionId is null)
        {
            return Conflict(info.ErrorCode?.ToString());
        }

        // Share link viewers always get an HLS stream, so that every request can be checked against the link.
        var deviceProfile = request.DeviceProfile;
        deviceProfile.DirectPlayProfiles = [];
        deviceProfile.TranscodingProfiles = deviceProfile.TranscodingProfiles
            .Where(p => p.Protocol == MediaStreamProtocol.hls)
            .ToArray();

        var maxBitrate = request.MaxStreamingBitrate ?? deviceProfile.MaxStreamingBitrate;

        // Track selections only apply to the selected media source, which is implied when there is only one
        var mediaSourceId = request.MediaSourceId
            ?? (info.MediaSources.Count == 1 ? info.MediaSources[0].Id : null)
            ?? string.Empty;
        foreach (var mediaSource in info.MediaSources)
        {
            _mediaInfoHelper.SetDeviceSpecificData(
                item,
                mediaSource,
                deviceProfile,
                User,
                maxBitrate,
                request.StartTimeTicks ?? 0,
                mediaSourceId,
                request.AudioStreamIndex,
                request.SubtitleStreamIndex,
                null,
                info.PlaySessionId,
                context.Owner.Id,
                enableDirectPlay: false,
                enableDirectStream: false,
                enableTranscoding: true,
                allowVideoStreamCopy: true,
                allowAudioStreamCopy: true,
                alwaysBurnInSubtitleWhenTranscoding: false,
                HttpContext.GetNormalizedRemoteIP());
        }

        _mediaInfoHelper.SortMediaSources(info, maxBitrate, item.Id);
        var source = info.MediaSources.FirstOrDefault(s =>
            !string.IsNullOrEmpty(s.TranscodingUrl)
            && s.TranscodingSubProtocol == MediaStreamProtocol.hls);
        if (source is null)
        {
            return Conflict(nameof(PlaybackErrorCode.NoCompatibleStream));
        }

        var burntInSubtitle = source.MediaStreams.FirstOrDefault(s =>
            s.Type == MediaStreamType.Subtitle
            && s.Index == source.DefaultSubtitleStreamIndex
            && s.DeliveryMethod == SubtitleDeliveryMethod.Encode);

        return new SharedPlaybackInfoDto
        {
            PlaySessionId = info.PlaySessionId,
            MediaSourceId = source.Id,
            StreamUrl = source.TranscodingUrl!,
            RunTimeTicks = source.RunTimeTicks ?? item.RunTimeTicks,
            AudioStreamIndex = source.DefaultAudioStreamIndex,
            SubtitleStreamIndex = burntInSubtitle?.Index,
            AudioStreams = source.MediaStreams
                .Where(s => s.Type == MediaStreamType.Audio)
                .Select(s => ToStreamDto(s, null))
                .ToList(),
            SubtitleStreams = source.MediaStreams
                .Where(s => s.Type == MediaStreamType.Subtitle)
                .Select(s => ToStreamDto(s, s.DeliveryMethod == SubtitleDeliveryMethod.External && s.IsExternalUrl != true ? s.DeliveryUrl : null))
                .ToList()
        };
    }

    /// <summary>
    /// Tells the server that the viewer is still playing.
    /// </summary>
    /// <response code="204">The viewer may keep playing.</response>
    /// <response code="409">The viewer is no longer counted as playing and must start playback again.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpPost("ShareLinks/Viewer/Heartbeat")]
    [Authorize(Policy = Policies.ShareLinkViewer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public ActionResult SharedPlaybackHeartbeat()
        => _shareLinkManager.Heartbeat(GetViewerContext()) ? NoContent() : Conflict();

    /// <summary>
    /// Stops playback, freeing the viewer slot.
    /// </summary>
    /// <response code="204">Playback stopped.</response>
    /// <returns>A <see cref="NoContentResult"/>.</returns>
    [HttpPost("ShareLinks/Viewer/Stop")]
    [Authorize(Policy = Policies.ShareLinkViewer)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<ActionResult> StopSharedPlayback()
    {
        await _shareLinkManager.StopPlaybackAsync(GetViewerContext()).ConfigureAwait(false);
        return NoContent();
    }

    private static ShareLinkCreateOptions ToCreateOptions(ShareLinkSettingsDto settings)
        => new()
        {
            Name = settings.Name,
            DateExpires = settings.DateExpires,
            Password = settings.Password,
            MaxPlays = settings.MaxPlays,
            MaxConcurrentViewers = settings.MaxConcurrentViewers,
            AllowDownload = settings.AllowDownload
        };

    private static SharedMediaStreamDto ToStreamDto(MediaStream stream, string? deliveryUrl)
        => new()
        {
            Index = stream.Index,
            DisplayTitle = stream.DisplayTitle,
            Language = stream.Language,
            IsDefault = stream.IsDefault,
            IsForced = stream.IsForced,
            DeliveryUrl = deliveryUrl
        };

    private ObjectResult Error(ShareLinkAccessStatus status)
    {
        var statusCode = status switch
        {
            ShareLinkAccessStatus.NotFound => StatusCodes.Status404NotFound,
            ShareLinkAccessStatus.Expired or ShareLinkAccessStatus.PlayLimitReached => StatusCodes.Status410Gone,
            ShareLinkAccessStatus.PasswordRequired or ShareLinkAccessStatus.InvalidPassword => StatusCodes.Status401Unauthorized,
            ShareLinkAccessStatus.TooManyAttempts => StatusCodes.Status429TooManyRequests,
            _ => StatusCodes.Status403Forbidden
        };

        return StatusCode(statusCode, new ShareLinkErrorDto { Status = status });
    }

    private User? GetCurrentUser()
    {
        var userId = User.GetUserId();
        return userId.Equals(default) ? null : _userManager.GetUserById(userId);
    }

    private ShareLinkViewerContext GetViewerContext()
        => HttpContext.Items[Auth.ShareLinkAuthenticationHandler.ViewerContextKey] as ShareLinkViewerContext
            ?? throw new InvalidOperationException("The share link viewer was not authenticated.");

    private async Task<ShareLink?> GetManageableShareLinkAsync(Guid shareLinkId)
    {
        var shareLink = await _shareLinkManager.GetAsync(shareLinkId).ConfigureAwait(false);
        if (shareLink is null)
        {
            return null;
        }

        if (!User.IsInRole(UserRoles.Administrator) && !shareLink.UserId.Equals(User.GetUserId()))
        {
            // Do not reveal that links of other users exist.
            return null;
        }

        return shareLink;
    }

    private ShareLinkDto ToDto(ShareLink shareLink)
    {
        var item = _libraryManager.GetItemById(shareLink.ItemId);
        var owner = _userManager.GetUserById(shareLink.UserId);
        return new ShareLinkDto
        {
            Id = shareLink.Id,
            Name = shareLink.Name,
            UserId = shareLink.UserId,
            UserName = owner?.Username,
            ItemId = shareLink.ItemId,
            ItemName = item is null ? null : GetDisplayName(item),
            ItemType = item?.GetBaseItemKind(),
            DateCreated = shareLink.DateCreated,
            DateExpires = shareLink.DateExpires,
            DateLastPlayed = shareLink.DateLastPlayed,
            HasPassword = shareLink.PasswordHash is not null,
            MaxPlays = shareLink.MaxPlays,
            PlayCount = shareLink.PlayCount,
            MaxConcurrentViewers = shareLink.MaxConcurrentViewers,
            ActiveViewers = _shareLinkManager.GetActiveViewerCount(shareLink.Id),
            AllowDownload = shareLink.AllowDownload,
            IsExpired = shareLink.DateExpires.HasValue && shareLink.DateExpires.Value <= DateTime.UtcNow
        };
    }

    private SharedContentDto? GetSharedContent(ShareLinkViewerContext context)
    {
        var root = _libraryManager.GetItemById(context.ShareLink.ItemId);
        var items = _shareLinkManager.GetPlayableItems(context);
        if (root is null || items.Count == 0)
        {
            return null;
        }

        var shareLink = context.ShareLink;
        var allowDownload = shareLink.AllowDownload
            && _configurationManager.Configuration.ShareLinkOptions.AllowDownloads
            && context.Owner.HasPermission(PermissionKind.EnableContentDownloading);

        return new SharedContentDto
        {
            Name = shareLink.Name,
            SharedBy = context.Owner.Username,
            DateExpires = shareLink.DateExpires,
            PlaysRemaining = shareLink.MaxPlays.HasValue ? Math.Max(0, shareLink.MaxPlays.Value - shareLink.PlayCount) : null,
            AllowDownload = allowDownload,
            Item = ToSharedItem(root, allowDownload),
            Items = items.Select(i => ToSharedItem(i, allowDownload)).ToList()
        };
    }

    private SharedItemDto ToSharedItem(BaseItem item, bool allowDownload)
    {
        var (primaryItem, primaryTag) = GetImage(item, ImageType.Primary);
        var (backdropItem, backdropTag) = GetImage(item, ImageType.Backdrop);

        return new SharedItemDto
        {
            Id = item.Id,
            Name = item.Name,
            Type = item.GetBaseItemKind(),
            MediaType = item.MediaType,
            Overview = item.Overview,
            ProductionYear = item.ProductionYear,
            RunTimeTicks = item.RunTimeTicks,
            OfficialRating = item.OfficialRating,
            Genres = item.Genres,
            IndexNumber = item.IndexNumber,
            ParentIndexNumber = item.ParentIndexNumber,
            SeriesName = (item as IHasSeries)?.SeriesName,
            SeasonName = (item as Episode)?.SeasonName,
            Album = (item as Audio)?.Album,
            Artists = (item as IHasArtist)?.Artists ?? Array.Empty<string>(),
            PrimaryImageItemId = primaryItem?.Id,
            PrimaryImageTag = primaryTag,
            BackdropImageItemId = backdropItem?.Id,
            BackdropImageTag = backdropTag,
            CanDownload = allowDownload && !item.IsFolder && item.CanDownload()
        };
    }

    private (BaseItem? Item, string? Tag) GetImage(BaseItem item, ImageType imageType)
    {
        // Episodes, seasons and tracks fall back to the images of their series or album.
        var candidates = new List<BaseItem> { item };
        switch (item)
        {
            case Episode episode:
                candidates.AddRange(new BaseItem?[] { episode.Season, episode.Series }.OfType<BaseItem>());
                break;
            case Season season when season.Series is not null:
                candidates.Add(season.Series);
                break;
            case Audio audio when audio.AlbumEntity is not null:
                candidates.Add(audio.AlbumEntity);
                break;
        }

        foreach (var candidate in candidates)
        {
            var image = candidate.GetImageInfo(imageType, 0);
            if (image is not null)
            {
                return (candidate, _imageProcessor.GetImageCacheTag(candidate, image));
            }
        }

        return (null, null);
    }

    private static string GetDisplayName(BaseItem item)
        => item switch
        {
            Episode episode when !string.IsNullOrEmpty(episode.SeriesName) => episode.SeriesName + " - " + episode.Name,
            Season season when !string.IsNullOrEmpty(season.SeriesName) => season.SeriesName + " - " + season.Name,
            _ => item.Name
        };
}
