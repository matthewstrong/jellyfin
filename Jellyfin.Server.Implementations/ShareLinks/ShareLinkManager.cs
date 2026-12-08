using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Jellyfin.Data;
using Jellyfin.Data.Enums;
using Jellyfin.Database.Implementations;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Entities.Security;
using Jellyfin.Database.Implementations.Enums;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Dto;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.ShareLinks;
using MediaBrowser.Model.Activity;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Cryptography;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.Library;
using MediaBrowser.Model.ShareLinks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Server.Implementations.ShareLinks;

/// <summary>
/// Manages public share links and the anonymous viewers that use them.
/// </summary>
/// <remarks>
/// Share links are stored in the database with a hash of their token. Viewers, the anonymous sessions created when a
/// link is redeemed, only live in memory together with a cache of the share links they belong to, so that the checks
/// made on every media request do not touch the database.
/// </remarks>
public sealed class ShareLinkManager : IShareLinkManager, IDisposable
{
    /// <summary>
    /// The number of wrong passwords allowed per link within <see cref="PasswordFailureWindow"/>.
    /// </summary>
    internal const int MaxPasswordFailures = 10;

    /// <summary>
    /// The maximum number of viewers a single link may have at once, playing or not.
    /// </summary>
    internal const int MaxViewersPerLink = 100;

    private const int MaxPasswordLength = 256;

    /// <summary>
    /// How long a viewer counts as watching after its last heartbeat or media request.
    /// </summary>
    internal static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(90);

    /// <summary>
    /// How long a viewer may be idle before it is removed.
    /// </summary>
    internal static readonly TimeSpan ViewerIdleTimeout = TimeSpan.FromHours(1);

    /// <summary>
    /// The maximum lifetime of a viewer.
    /// </summary>
    internal static readonly TimeSpan ViewerMaxLifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// The window in which wrong passwords are counted.
    /// </summary>
    internal static readonly TimeSpan PasswordFailureWindow = TimeSpan.FromMinutes(15);

    /// <summary>
    /// How far an expiry date may exceed the maximum lifetime, to allow for clients whose clock differs from the server.
    /// </summary>
    internal static readonly TimeSpan ExpirySlack = TimeSpan.FromHours(1);

    private readonly IDbContextFactory<JellyfinDbContext> _dbProvider;
    private readonly IServerConfigurationManager _configurationManager;
    private readonly IUserManager _userManager;
    private readonly ILibraryManager _libraryManager;
    private readonly ICryptoProvider _cryptoProvider;
    private readonly INetworkManager _networkManager;
    private readonly ITranscodeManager _transcodeManager;
    private readonly IActivityManager _activityManager;
    private readonly ILocalizationManager _localizationManager;
    private readonly ILogger<ShareLinkManager> _logger;
    private readonly TimeProvider _timeProvider;

    // Keyed by the hash of the viewer token.
    private readonly ConcurrentDictionary<string, ShareLinkViewer> _viewers = new(StringComparer.Ordinal);

    // Detached snapshots of the links that have viewers. A snapshot is replaced, never mutated.
    private readonly ConcurrentDictionary<Guid, ShareLink> _links = new();
    private readonly ConcurrentDictionary<Guid, SemaphoreSlim> _linkLocks = new();
    private readonly ConcurrentDictionary<Guid, PasswordFailures> _passwordFailures = new();
    private readonly ITimer _cleanupTimer;

    /// <summary>
    /// Initializes a new instance of the <see cref="ShareLinkManager"/> class.
    /// </summary>
    /// <param name="dbProvider">The database context factory.</param>
    /// <param name="configurationManager">The server configuration manager.</param>
    /// <param name="userManager">The user manager.</param>
    /// <param name="libraryManager">The library manager.</param>
    /// <param name="cryptoProvider">The crypto provider.</param>
    /// <param name="networkManager">The network manager.</param>
    /// <param name="transcodeManager">The transcode manager.</param>
    /// <param name="activityManager">The activity manager.</param>
    /// <param name="localizationManager">The localization manager.</param>
    /// <param name="logger">The logger.</param>
    /// <param name="timeProvider">The time provider.</param>
    public ShareLinkManager(
        IDbContextFactory<JellyfinDbContext> dbProvider,
        IServerConfigurationManager configurationManager,
        IUserManager userManager,
        ILibraryManager libraryManager,
        ICryptoProvider cryptoProvider,
        INetworkManager networkManager,
        ITranscodeManager transcodeManager,
        IActivityManager activityManager,
        ILocalizationManager localizationManager,
        ILogger<ShareLinkManager> logger,
        TimeProvider? timeProvider = null)
    {
        _dbProvider = dbProvider;
        _configurationManager = configurationManager;
        _userManager = userManager;
        _libraryManager = libraryManager;
        _cryptoProvider = cryptoProvider;
        _networkManager = networkManager;
        _transcodeManager = transcodeManager;
        _activityManager = activityManager;
        _localizationManager = localizationManager;
        _logger = logger;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _cleanupTimer = _timeProvider.CreateTimer(_ => CleanupViewers(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    private ShareLinkOptions Options => _configurationManager.Configuration.ShareLinkOptions;

    private DateTime UtcNow => _timeProvider.GetUtcNow().UtcDateTime;

    /// <inheritdoc />
    public bool CanCreate(User user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return Options.Enabled
            && !user.HasPermission(PermissionKind.IsDisabled)
            && user.HasPermission(PermissionKind.EnablePublicSharing)
            && user.HasPermission(PermissionKind.EnableMediaPlayback);
    }

    /// <inheritdoc />
    public bool IsShareable(BaseItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.IsVirtualItem || item.SourceType != SourceType.Library)
        {
            return false;
        }

        if (item is Series or Season or MusicAlbum)
        {
            return true;
        }

        return IsPlayable(item);
    }

    /// <inheritdoc />
    public async Task<(ShareLink ShareLink, string Token)> CreateAsync(User user, BaseItem item, ShareLinkCreateOptions options)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(options);

        if (!CanCreate(user) || !item.IsVisibleStandalone(user) || item.GetPlayAccess(user) != PlayAccess.Full)
        {
            throw new UnauthorizedAccessException("The user is not allowed to share this item.");
        }

        if (!IsShareable(item))
        {
            throw new ArgumentException("This item cannot be shared.", nameof(item));
        }

        ValidateOptions(user, options, options.Password, requirePassword: Options.RequirePassword);

        var token = ShareLinkTokens.CreateLinkToken();
        var shareLink = new ShareLink(user.Id, item.Id, ShareLinkTokens.Hash(token))
        {
            Name = NormalizeName(options.Name),
            DateExpires = options.DateExpires?.ToUniversalTime(),
            PasswordHash = HashPassword(options.Password),
            MaxPlays = options.MaxPlays,
            MaxConcurrentViewers = options.MaxConcurrentViewers,
            AllowDownload = options.AllowDownload
        };

        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            dbContext.ShareLinks.Add(shareLink);
            await dbContext.SaveChangesAsync().ConfigureAwait(false);
        }

        _logger.LogInformation("User {UserName} created share link {ShareLinkId} for item {ItemId}", user.Username, shareLink.Id, item.Id);
        await LogActivityAsync(
                "ShareLinkCreatedWithValues",
                "ShareLinkCreated",
                user.Id,
                item,
                null,
                user.Username,
                GetItemDisplayName(item))
            .ConfigureAwait(false);

        return (shareLink, token);
    }

    /// <inheritdoc />
    public async Task<ShareLink?> GetAsync(Guid id)
    {
        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            return await dbContext.ShareLinks
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id.Equals(id))
                .ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ShareLink>> GetAllAsync(Guid? userId)
    {
        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            var query = dbContext.ShareLinks.AsNoTracking();
            if (userId.HasValue)
            {
                var id = userId.Value;
                query = query.Where(e => e.UserId.Equals(id));
            }

            return await query
                .OrderByDescending(e => e.DateCreated)
                .ToListAsync()
                .ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    public async Task<ShareLink> UpdateAsync(ShareLink shareLink, ShareLinkUpdateOptions options)
    {
        ArgumentNullException.ThrowIfNull(shareLink);
        ArgumentNullException.ThrowIfNull(options);

        var owner = _userManager.GetUserById(shareLink.UserId)
            ?? throw new ArgumentException("The owner of the share link no longer exists.", nameof(shareLink));

        var hasPassword = options.RemovePassword ? !string.IsNullOrEmpty(options.Password) : !string.IsNullOrEmpty(options.Password) || shareLink.PasswordHash is not null;
        ValidateOptions(owner, options, options.Password, requirePassword: Options.RequirePassword && !hasPassword);

        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            var entity = await dbContext.ShareLinks.FirstOrDefaultAsync(e => e.Id.Equals(shareLink.Id)).ConfigureAwait(false)
                ?? throw new ArgumentException("The share link no longer exists.", nameof(shareLink));

            entity.Name = NormalizeName(options.Name);
            entity.DateExpires = options.DateExpires?.ToUniversalTime();
            entity.MaxPlays = options.MaxPlays;
            entity.MaxConcurrentViewers = options.MaxConcurrentViewers;
            entity.AllowDownload = options.AllowDownload;
            if (!string.IsNullOrEmpty(options.Password))
            {
                entity.PasswordHash = HashPassword(options.Password);
            }
            else if (options.RemovePassword)
            {
                entity.PasswordHash = null;
            }

            entity.DateModified = UtcNow;
            await dbContext.SaveChangesAsync().ConfigureAwait(false);

            dbContext.Entry(entity).State = EntityState.Detached;
            if (_links.ContainsKey(entity.Id))
            {
                _links[entity.Id] = entity;
            }

            if (!entity.AllowDownload)
            {
                foreach (var viewer in GetViewers(entity.Id))
                {
                    viewer.DownloadItemId = null;
                }
            }

            return entity;
        }
    }

    /// <inheritdoc />
    public async Task<string> RegenerateTokenAsync(ShareLink shareLink)
    {
        ArgumentNullException.ThrowIfNull(shareLink);

        var token = ShareLinkTokens.CreateLinkToken();
        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            var updated = await dbContext.ShareLinks
                .Where(e => e.Id.Equals(shareLink.Id))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(e => e.TokenHash, ShareLinkTokens.Hash(token))
                    .SetProperty(e => e.DateModified, UtcNow))
                .ConfigureAwait(false);

            if (updated == 0)
            {
                throw new ArgumentException("The share link no longer exists.", nameof(shareLink));
            }
        }

        await DisconnectViewersAsync(shareLink.Id).ConfigureAwait(false);
        return token;
    }

    /// <inheritdoc />
    public async Task DeleteAsync(ShareLink shareLink)
    {
        ArgumentNullException.ThrowIfNull(shareLink);

        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            await dbContext.ShareLinks
                .Where(e => e.Id.Equals(shareLink.Id))
                .ExecuteDeleteAsync()
                .ConfigureAwait(false);
        }

        await DisconnectViewersAsync(shareLink.Id).ConfigureAwait(false);
        _passwordFailures.TryRemove(shareLink.Id, out _);
        _logger.LogInformation("Share link {ShareLinkId} was deleted", shareLink.Id);
    }

    /// <inheritdoc />
    public async Task<int> DeleteExpiredAsync(TimeSpan retention)
    {
        var cutoff = UtcNow - retention;
        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            var expiredIds = await dbContext.ShareLinks
                .Where(e => e.DateExpires != null && e.DateExpires < cutoff)
                .Select(e => e.Id)
                .ToListAsync()
                .ConfigureAwait(false);

            if (expiredIds.Count == 0)
            {
                return 0;
            }

            await dbContext.ShareLinks
                .Where(e => expiredIds.Contains(e.Id))
                .ExecuteDeleteAsync()
                .ConfigureAwait(false);

            foreach (var id in expiredIds)
            {
                await DisconnectViewersAsync(id).ConfigureAwait(false);
                _passwordFailures.TryRemove(id, out _);
            }

            return expiredIds.Count;
        }
    }

    /// <inheritdoc />
    public int GetActiveViewerCount(Guid shareLinkId)
    {
        var now = UtcNow;
        return GetViewers(shareLinkId).Count(v => IsWatching(v, now));
    }

    /// <inheritdoc />
    public async Task<ShareLinkRedeemResult> RedeemAsync(string token, string? password, IPAddress remoteAddress)
    {
        ArgumentNullException.ThrowIfNull(remoteAddress);

        var shareLink = await FindByTokenAsync(token).ConfigureAwait(false);
        if (shareLink is null)
        {
            return new ShareLinkRedeemResult(ShareLinkAccessStatus.NotFound);
        }

        var status = GetLinkStatus(shareLink, out var owner);
        if (status == ShareLinkAccessStatus.Success && !IsRemoteAccessAllowed(owner!, remoteAddress))
        {
            status = ShareLinkAccessStatus.Unavailable;
        }

        if (status != ShareLinkAccessStatus.Success)
        {
            return new ShareLinkRedeemResult(status, shareLink);
        }

        if (shareLink.PasswordHash is not null)
        {
            var passwordStatus = await CheckPasswordAsync(shareLink, owner!, password, remoteAddress).ConfigureAwait(false);
            if (passwordStatus != ShareLinkAccessStatus.Success)
            {
                return new ShareLinkRedeemResult(passwordStatus, shareLink);
            }
        }

        var viewers = GetViewers(shareLink.Id).ToList();
        if (viewers.Count >= MaxViewersPerLink)
        {
            // Make room by dropping the longest idle viewer that is not watching.
            var now = UtcNow;
            var idle = viewers.Where(v => !IsWatching(v, now)).MinBy(v => v.DateLastActivity);
            if (idle is null)
            {
                return new ShareLinkRedeemResult(ShareLinkAccessStatus.ViewerLimitReached, shareLink);
            }

            RemoveViewer(idle);
        }

        var viewerToken = ShareLinkTokens.CreateViewerToken();
        var viewer = new ShareLinkViewer(shareLink.Id, shareLink.UserId, remoteAddress, UtcNow);
        _links[shareLink.Id] = shareLink;
        _viewers[ShareLinkTokens.Hash(viewerToken)] = viewer;

        return new ShareLinkRedeemResult(ShareLinkAccessStatus.Success, shareLink, viewer, viewerToken);
    }

    /// <inheritdoc />
    public Task<(ShareLinkAccessStatus Status, ShareLinkViewerContext? Context)> ValidateViewerAsync(string viewerToken, IPAddress remoteAddress)
    {
        ArgumentNullException.ThrowIfNull(remoteAddress);

        if (!ShareLinkTokens.IsViewerToken(viewerToken))
        {
            return Task.FromResult<(ShareLinkAccessStatus, ShareLinkViewerContext?)>((ShareLinkAccessStatus.NotFound, null));
        }

        var tokenHash = ShareLinkTokens.Hash(viewerToken);
        if (!_viewers.TryGetValue(tokenHash, out var viewer))
        {
            return Task.FromResult<(ShareLinkAccessStatus, ShareLinkViewerContext?)>((ShareLinkAccessStatus.NotFound, null));
        }

        var now = UtcNow;
        if (now - viewer.DateLastActivity > ViewerIdleTimeout || now - viewer.DateCreated > ViewerMaxLifetime
            || !_links.TryGetValue(viewer.ShareLinkId, out var shareLink))
        {
            RemoveViewer(viewer);
            return Task.FromResult<(ShareLinkAccessStatus, ShareLinkViewerContext?)>((ShareLinkAccessStatus.NotFound, null));
        }

        var status = GetLinkStatus(shareLink, out var owner, checkPlayLimit: false);
        if (status == ShareLinkAccessStatus.Success && !IsRemoteAccessAllowed(owner!, remoteAddress))
        {
            status = ShareLinkAccessStatus.Unavailable;
        }

        if (status != ShareLinkAccessStatus.Success)
        {
            return Task.FromResult<(ShareLinkAccessStatus, ShareLinkViewerContext?)>((status, null));
        }

        viewer.DateLastActivity = now;
        return Task.FromResult<(ShareLinkAccessStatus, ShareLinkViewerContext?)>(
            (ShareLinkAccessStatus.Success, new ShareLinkViewerContext(viewer, shareLink, owner!)));
    }

    /// <inheritdoc />
    public IReadOnlyList<BaseItem> GetPlayableItems(ShareLinkViewerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var root = GetRootItem(context);
        if (root is null)
        {
            return Array.Empty<BaseItem>();
        }

        var owner = context.Owner;
        IEnumerable<BaseItem> items = root switch
        {
            Series series => series.GetEpisodes(owner, new DtoOptions(false), false),
            Season season => season.GetEpisodes(owner, new DtoOptions(false), false),
            MusicAlbum album => album.GetRecursiveChildren(i => i is Audio)
                .OrderBy(i => i.ParentIndexNumber ?? 1)
                .ThenBy(i => i.IndexNumber ?? int.MaxValue)
                .ThenBy(i => i.SortName, StringComparer.OrdinalIgnoreCase),
            _ => [root]
        };

        return items.Where(i => IsPlayable(i) && i.IsVisibleStandalone(owner)).ToList();
    }

    /// <inheritdoc />
    public BaseItem? GetSharedItem(ShareLinkViewerContext context, Guid itemId)
    {
        ArgumentNullException.ThrowIfNull(context);

        var root = GetRootItem(context);
        if (root is null)
        {
            return null;
        }

        var item = itemId.Equals(root.Id) ? root : _libraryManager.GetItemById(itemId);
        if (item is null || !IsPlayable(item) || !item.IsVisibleStandalone(context.Owner) || !IsInScope(root, item))
        {
            return null;
        }

        return item;
    }

    /// <inheritdoc />
    public async Task<ShareLinkAccessStatus> StartPlaybackAsync(ShareLinkViewerContext context, BaseItem item, bool download)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(item);

        var viewer = context.Viewer;
        var owner = context.Owner;
        var shareLink = context.ShareLink;

        if (GetSharedItem(context, item.Id) is null || item.GetPlayAccess(owner) != PlayAccess.Full)
        {
            return ShareLinkAccessStatus.Forbidden;
        }

        if (download && !CanDownload(shareLink, owner, item))
        {
            return ShareLinkAccessStatus.Forbidden;
        }

        var linkLock = _linkLocks.GetOrAdd(shareLink.Id, _ => new SemaphoreSlim(1, 1));
        await linkLock.WaitAsync().ConfigureAwait(false);
        Guid? previousItemId;
        try
        {
            var now = UtcNow;
            var resumesCurrentPlay = !download && IsWatching(viewer, now) && IsSameItem(viewer.PlayingItemId, item.Id);
            if (resumesCurrentPlay)
            {
                viewer.DateLastHeartbeat = now;
                return ShareLinkAccessStatus.Success;
            }

            if (!download && shareLink.MaxConcurrentViewers is int maxViewers && !IsWatching(viewer, now))
            {
                var watching = GetViewers(shareLink.Id).Count(v => IsWatching(v, now));
                if (watching >= maxViewers)
                {
                    return ShareLinkAccessStatus.ViewerLimitReached;
                }
            }

            var status = await TryCountPlayAsync(shareLink.Id, now).ConfigureAwait(false);
            if (status != ShareLinkAccessStatus.Success)
            {
                return status;
            }

            previousItemId = viewer.PlayingItemId;
            if (download)
            {
                viewer.DownloadItemId = item.Id;
            }
            else
            {
                viewer.PlayingItemId = item.Id;
                viewer.DateLastHeartbeat = now;
            }
        }
        finally
        {
            linkLock.Release();
        }

        if (!download && previousItemId.HasValue && !previousItemId.Value.Equals(item.Id))
        {
            await KillTranscodesAsync(viewer).ConfigureAwait(false);
        }

        await LogActivityAsync(
                download ? "ShareLinkDownloadWithValues" : "ShareLinkPlaybackWithValues",
                download ? "ShareLinkDownload" : "ShareLinkPlayback",
                owner.Id,
                item,
                viewer.RemoteAddress,
                GetItemDisplayName(item),
                owner.Username)
            .ConfigureAwait(false);

        return ShareLinkAccessStatus.Success;
    }

    /// <inheritdoc />
    public bool Heartbeat(ShareLinkViewerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var viewer = context.Viewer;
        var now = UtcNow;
        if (!IsWatching(viewer, now))
        {
            return false;
        }

        viewer.DateLastHeartbeat = now;
        return true;
    }

    /// <inheritdoc />
    public Task StopPlaybackAsync(ShareLinkViewerContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var viewer = context.Viewer;
        viewer.PlayingItemId = null;
        viewer.DateLastHeartbeat = null;
        return KillTranscodesAsync(viewer);
    }

    /// <inheritdoc />
    public bool AuthorizeMediaRequest(ShareLinkViewerContext context, Guid itemId, bool download)
    {
        ArgumentNullException.ThrowIfNull(context);

        var viewer = context.Viewer;
        if (download)
        {
            return IsSameItem(viewer.DownloadItemId, itemId)
                && CanDownload(context.ShareLink, context.Owner, null);
        }

        var now = UtcNow;
        if (!IsWatching(viewer, now) || !IsSameItem(viewer.PlayingItemId, itemId))
        {
            return false;
        }

        // Media requests keep the viewer counted as watching, so players that do not send heartbeats still work.
        viewer.DateLastHeartbeat = now;
        return true;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _cleanupTimer.Dispose();
        foreach (var linkLock in _linkLocks.Values)
        {
            linkLock.Dispose();
        }
    }

    /// <summary>
    /// Gets a value indicating whether an item can be played through a share link.
    /// </summary>
    /// <param name="item">The item.</param>
    /// <returns><c>true</c> if the item is a playable library video or audio item.</returns>
    internal static bool IsPlayable(BaseItem item)
        => !item.IsFolder
            && !item.IsVirtualItem
            && item.SourceType == SourceType.Library
            && item is not LiveTvChannel and not LiveTvProgram
            && (item.MediaType == MediaType.Video || item.MediaType == MediaType.Audio);

    /// <summary>
    /// Gets a value indicating whether an item is the shared item or one of its children.
    /// </summary>
    /// <param name="root">The shared item.</param>
    /// <param name="item">The item to check.</param>
    /// <returns><c>true</c> if the item is part of the share.</returns>
    internal static bool IsInScope(BaseItem root, BaseItem item)
    {
        if (item.Id.Equals(root.Id))
        {
            return true;
        }

        if (!root.IsFolder)
        {
            return false;
        }

        if (item is Episode episode)
        {
            return episode.SeriesId.Equals(root.Id) || episode.SeasonId.Equals(root.Id);
        }

        return item.GetParents().Any(p => p.Id.Equals(root.Id));
    }

    private static bool IsSameItem(Guid? grantedItemId, Guid itemId)
        => grantedItemId.HasValue && grantedItemId.Value.Equals(itemId);

    private static bool IsWatching(ShareLinkViewer viewer, DateTime now)
        => viewer.PlayingItemId.HasValue
            && viewer.DateLastHeartbeat.HasValue
            && now - viewer.DateLastHeartbeat.Value < HeartbeatTimeout;

    private static string? NormalizeName(string? name)
        => string.IsNullOrWhiteSpace(name) ? null : name.Trim();

    private static string GetItemDisplayName(BaseItem item)
        => item switch
        {
            Episode episode when !string.IsNullOrEmpty(episode.SeriesName) => episode.SeriesName + " - " + episode.Name,
            Season season when !string.IsNullOrEmpty(season.SeriesName) => season.SeriesName + " - " + season.Name,
            Audio audio when audio.Artists.Count > 0 => audio.Artists[0] + " - " + audio.Name,
            _ => item.Name
        };

    private void ValidateOptions(User user, ShareLinkCreateOptions options, string? newPassword, bool requirePassword)
    {
        var now = UtcNow;
        var maxLifetimeDays = Options.MaxLifetimeDays;

        if (options.Name?.Trim().Length > 128)
        {
            throw new ArgumentException("The name must be at most 128 characters long.");
        }

        if (options.DateExpires.HasValue && options.DateExpires.Value.ToUniversalTime() <= now)
        {
            throw new ArgumentException("The expiry date must be in the future.");
        }

        if (maxLifetimeDays > 0)
        {
            if (!options.DateExpires.HasValue)
            {
                throw new ArgumentException("Share links must expire on this server.");
            }

            // Allow some slack, as clients compute the expiry date with their own clock
            if (options.DateExpires.Value.ToUniversalTime() > now.AddDays(maxLifetimeDays).Add(ExpirySlack))
            {
                throw new ArgumentException(
                    string.Format(CultureInfo.InvariantCulture, "Share links may last at most {0} days on this server.", maxLifetimeDays));
            }
        }

        if (requirePassword && string.IsNullOrEmpty(newPassword))
        {
            throw new ArgumentException("Share links must have a password on this server.");
        }

        if (newPassword?.Length > MaxPasswordLength)
        {
            throw new ArgumentException("The password is too long.");
        }

        if (options.MaxPlays < 1)
        {
            throw new ArgumentException("The play limit must be at least 1.");
        }

        if (options.MaxConcurrentViewers < 1)
        {
            throw new ArgumentException("The viewer limit must be at least 1.");
        }

        if (options.AllowDownload && (!Options.AllowDownloads || !user.HasPermission(PermissionKind.EnableContentDownloading)))
        {
            throw new ArgumentException("Downloads are not allowed for this share link.");
        }
    }

    private string? HashPassword(string? password)
        => string.IsNullOrEmpty(password) ? null : _cryptoProvider.CreatePasswordHash(password).ToString();

    private async Task<ShareLink?> FindByTokenAsync(string token)
    {
        if (string.IsNullOrEmpty(token) || token.Length > 128 || ShareLinkTokens.IsViewerToken(token))
        {
            return null;
        }

        var tokenHash = ShareLinkTokens.Hash(token);
        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            return await dbContext.ShareLinks
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.TokenHash == tokenHash)
                .ConfigureAwait(false);
        }
    }

    private ShareLinkAccessStatus GetLinkStatus(ShareLink shareLink, out User? owner, bool checkPlayLimit = true)
    {
        owner = null;
        if (!Options.Enabled)
        {
            return ShareLinkAccessStatus.Unavailable;
        }

        if (shareLink.DateExpires.HasValue && shareLink.DateExpires.Value <= UtcNow)
        {
            return ShareLinkAccessStatus.Expired;
        }

        if (checkPlayLimit && shareLink.MaxPlays.HasValue && shareLink.PlayCount >= shareLink.MaxPlays.Value)
        {
            return ShareLinkAccessStatus.PlayLimitReached;
        }

        owner = _userManager.GetUserById(shareLink.UserId);
        if (owner is null || !CanCreate(owner) || !owner.IsParentalScheduleAllowed())
        {
            owner = null;
            return ShareLinkAccessStatus.Unavailable;
        }

        return ShareLinkAccessStatus.Success;
    }

    private bool IsRemoteAccessAllowed(User owner, IPAddress remoteAddress)
        => owner.HasPermission(PermissionKind.EnableRemoteAccess) || _networkManager.IsInLocalNetwork(remoteAddress);

    private bool CanDownload(ShareLink shareLink, User owner, BaseItem? item)
        => shareLink.AllowDownload
            && Options.AllowDownloads
            && owner.HasPermission(PermissionKind.EnableContentDownloading)
            && (item is null || item.CanDownload());

    private BaseItem? GetRootItem(ShareLinkViewerContext context)
    {
        var root = _libraryManager.GetItemById(context.ShareLink.ItemId);
        if (root is null || !IsShareable(root) || !root.IsVisibleStandalone(context.Owner))
        {
            return null;
        }

        return root;
    }

    private async Task<ShareLinkAccessStatus> CheckPasswordAsync(ShareLink shareLink, User owner, string? password, IPAddress remoteAddress)
    {
        var now = UtcNow;
        if (_passwordFailures.TryGetValue(shareLink.Id, out var failures)
            && now - failures.WindowStart < PasswordFailureWindow
            && failures.Count >= MaxPasswordFailures)
        {
            return ShareLinkAccessStatus.TooManyAttempts;
        }

        if (string.IsNullOrEmpty(password))
        {
            return ShareLinkAccessStatus.PasswordRequired;
        }

        if (password.Length <= MaxPasswordLength
            && _cryptoProvider.Verify(PasswordHash.Parse(shareLink.PasswordHash!), password))
        {
            _passwordFailures.TryRemove(shareLink.Id, out _);
            return ShareLinkAccessStatus.Success;
        }

        var updated = _passwordFailures.AddOrUpdate(
            shareLink.Id,
            _ => new PasswordFailures(now, 1),
            (_, existing) => now - existing.WindowStart < PasswordFailureWindow
                ? existing with { Count = existing.Count + 1 }
                : new PasswordFailures(now, 1));

        _logger.LogInformation("Wrong password for share link {ShareLinkId} from {RemoteAddress}", shareLink.Id, remoteAddress);
        if (updated.Count == MaxPasswordFailures)
        {
            _logger.LogWarning("Share link {ShareLinkId} is locked after too many wrong passwords", shareLink.Id);
            await LogActivityAsync(
                    "ShareLinkLockedWithValues",
                    "ShareLinkLocked",
                    owner.Id,
                    null,
                    remoteAddress,
                    owner.Username)
                .ConfigureAwait(false);
        }

        return ShareLinkAccessStatus.InvalidPassword;
    }

    private async Task<ShareLinkAccessStatus> TryCountPlayAsync(Guid shareLinkId, DateTime now)
    {
        var dbContext = await _dbProvider.CreateDbContextAsync().ConfigureAwait(false);
        await using (dbContext.ConfigureAwait(false))
        {
            // Check and increment in one statement so that parallel requests cannot exceed the play limit.
            var updated = await dbContext.ShareLinks
                .Where(e => e.Id.Equals(shareLinkId)
                    && (e.MaxPlays == null || e.PlayCount < e.MaxPlays)
                    && (e.DateExpires == null || e.DateExpires > now))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(e => e.PlayCount, e => e.PlayCount + 1)
                    .SetProperty(e => e.DateLastPlayed, now))
                .ConfigureAwait(false);

            var current = await dbContext.ShareLinks
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id.Equals(shareLinkId))
                .ConfigureAwait(false);

            if (current is null)
            {
                return ShareLinkAccessStatus.NotFound;
            }

            if (_links.ContainsKey(shareLinkId))
            {
                _links[shareLinkId] = current;
            }

            if (updated > 0)
            {
                return ShareLinkAccessStatus.Success;
            }

            return current.DateExpires.HasValue && current.DateExpires.Value <= now
                ? ShareLinkAccessStatus.Expired
                : ShareLinkAccessStatus.PlayLimitReached;
        }
    }

    private IEnumerable<ShareLinkViewer> GetViewers(Guid shareLinkId)
        => _viewers.Values.Where(v => v.ShareLinkId.Equals(shareLinkId));

    private void RemoveViewer(ShareLinkViewer viewer)
    {
        foreach (var entry in _viewers)
        {
            if (ReferenceEquals(entry.Value, viewer))
            {
                _viewers.TryRemove(entry);
                break;
            }
        }
    }

    private async Task DisconnectViewersAsync(Guid shareLinkId)
    {
        foreach (var entry in _viewers.Where(e => e.Value.ShareLinkId.Equals(shareLinkId)).ToList())
        {
            _viewers.TryRemove(entry);
            await KillTranscodesAsync(entry.Value).ConfigureAwait(false);
        }

        _links.TryRemove(shareLinkId, out _);
        if (_linkLocks.TryRemove(shareLinkId, out var linkLock))
        {
            linkLock.Dispose();
        }
    }

    private async Task KillTranscodesAsync(ShareLinkViewer viewer)
    {
        try
        {
            await _transcodeManager.KillTranscodingJobs(viewer.DeviceId, null, _ => true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error stopping transcodes of share link viewer {ViewerId}", viewer.Id);
        }
    }

    private void CleanupViewers()
    {
        try
        {
            var now = UtcNow;
            foreach (var entry in _viewers)
            {
                var viewer = entry.Value;
                var linkGone = !_links.TryGetValue(viewer.ShareLinkId, out var shareLink)
                    || (shareLink.DateExpires.HasValue && shareLink.DateExpires.Value <= now)
                    || !Options.Enabled;

                if (linkGone || now - viewer.DateLastActivity > ViewerIdleTimeout || now - viewer.DateCreated > ViewerMaxLifetime)
                {
                    _viewers.TryRemove(entry);
                    _ = KillTranscodesAsync(viewer);
                    continue;
                }

                if (viewer.PlayingItemId.HasValue && !IsWatching(viewer, now))
                {
                    // The viewer stopped sending heartbeats, so free its slot.
                    viewer.PlayingItemId = null;
                    viewer.DateLastHeartbeat = null;
                }
            }

            foreach (var linkId in _links.Keys)
            {
                if (!_viewers.Values.Any(v => v.ShareLinkId.Equals(linkId)))
                {
                    _links.TryRemove(linkId, out _);
                    if (_linkLocks.TryRemove(linkId, out var linkLock))
                    {
                        linkLock.Dispose();
                    }
                }
            }

            foreach (var entry in _passwordFailures)
            {
                if (now - entry.Value.WindowStart >= PasswordFailureWindow)
                {
                    _passwordFailures.TryRemove(entry);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error cleaning up share link viewers");
        }
    }

    private async Task LogActivityAsync(string messageKey, string type, Guid userId, BaseItem? item, IPAddress? remoteAddress, params object[] values)
    {
        try
        {
            await _activityManager.CreateAsync(new ActivityLog(
                    string.Format(CultureInfo.InvariantCulture, _localizationManager.GetServerLocalizedString(messageKey), values),
                    type,
                    userId)
                {
                    ItemId = item?.Id.ToString("N", CultureInfo.InvariantCulture),
                    ShortOverview = remoteAddress is null
                        ? null
                        : string.Format(CultureInfo.InvariantCulture, _localizationManager.GetServerLocalizedString("LabelIpAddressValue"), remoteAddress)
                })
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error writing share link activity");
        }
    }

    private sealed record PasswordFailures(DateTime WindowStart, int Count);
}
