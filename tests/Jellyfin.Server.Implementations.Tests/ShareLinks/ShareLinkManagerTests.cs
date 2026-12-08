using System;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Emby.Server.Implementations.Cryptography;
using Jellyfin.Data;
using Jellyfin.Database.Implementations;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Database.Implementations.Enums;
using Jellyfin.Database.Implementations.Locking;
using Jellyfin.Database.Providers.Sqlite;
using Jellyfin.Server.Implementations.ShareLinks;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.MediaEncoding;
using MediaBrowser.Controller.ShareLinks;
using MediaBrowser.Model.Activity;
using MediaBrowser.Model.Configuration;
using MediaBrowser.Model.Globalization;
using MediaBrowser.Model.ShareLinks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Jellyfin.Server.Implementations.Tests.ShareLinks;

public sealed class ShareLinkManagerTests : IDisposable
{
    private static readonly IPAddress _remoteAddress = IPAddress.Parse("203.0.113.10");

    private readonly SqliteConnection _connection;
    private readonly DbContextOptions<JellyfinDbContext> _dbOptions;
    private readonly ServerConfiguration _configuration = new();
    private readonly ManualTimeProvider _time = new(new DateTimeOffset(2026, 12, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly Mock<ITranscodeManager> _transcodeManager = new();
    private readonly Mock<ILibraryManager> _libraryManager = new();
    private readonly User _owner;
    private readonly Movie _movie;
    private readonly ShareLinkManager _manager;

    public ShareLinkManagerTests()
    {
        _connection = new SqliteConnection("Data Source=:memory:");
        _connection.Open();
        _dbOptions = new DbContextOptionsBuilder<JellyfinDbContext>().UseSqlite(_connection).Options;

        _owner = new User("owner", "auth", "reset");
        _owner.AddDefaultPermissions();
        _movie = CreateMovie();

        using (var context = CreateDbContext())
        {
            context.Database.EnsureCreated();
            context.Users.Add(_owner);
            context.BaseItems.Add(new BaseItemEntity { Id = _movie.Id, Type = typeof(Movie).FullName! });
            context.SaveChanges();
        }

        _configuration.ShareLinkOptions.Enabled = true;
        _configuration.ShareLinkOptions.MaxLifetimeDays = 30;

        var dbFactory = new Mock<IDbContextFactory<JellyfinDbContext>>();
        dbFactory.Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>())).ReturnsAsync(CreateDbContext);

        var configurationManager = new Mock<IServerConfigurationManager>();
        configurationManager.Setup(c => c.Configuration).Returns(_configuration);

        var userManager = new Mock<IUserManager>();
        userManager.Setup(u => u.GetUserById(_owner.Id)).Returns(_owner);

        _libraryManager.Setup(l => l.GetItemById(_movie.Id)).Returns(_movie);

        var networkManager = new Mock<INetworkManager>();
        networkManager.Setup(n => n.IsInLocalNetwork(It.IsAny<IPAddress>())).Returns(false);

        var localization = new Mock<ILocalizationManager>();
        localization.Setup(l => l.GetServerLocalizedString(It.IsAny<string>())).Returns("{0}");

        _manager = new ShareLinkManager(
            dbFactory.Object,
            configurationManager.Object,
            userManager.Object,
            _libraryManager.Object,
            new CryptographyProvider(),
            networkManager.Object,
            _transcodeManager.Object,
            Mock.Of<IActivityManager>(),
            localization.Object,
            NullLogger<ShareLinkManager>.Instance,
            _time);
    }

    private DateTime Now => _time.GetUtcNow().UtcDateTime;

    public void Dispose()
    {
        _manager.Dispose();
        _connection.Dispose();
    }

    [Fact]
    public async Task CreateAsync_StoresOnlyTokenHash()
    {
        var (shareLink, token) = await _manager.CreateAsync(_owner, _movie, Options());

        Assert.False(string.IsNullOrEmpty(token));
        Assert.Equal(ShareLinkTokens.Hash(token), shareLink.TokenHash);
        Assert.NotEqual(token, shareLink.TokenHash);
        Assert.Null(shareLink.PasswordHash);

        var stored = Assert.Single(await _manager.GetAllAsync(_owner.Id));
        Assert.Equal(shareLink.Id, stored.Id);
    }

    [Fact]
    public async Task CreateAsync_HashesPassword()
    {
        var (shareLink, _) = await _manager.CreateAsync(_owner, _movie, Options(password: "secret"));

        Assert.NotNull(shareLink.PasswordHash);
        Assert.DoesNotContain("secret", shareLink.PasswordHash, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateAsync_SharingDisabled_Throws()
    {
        _configuration.ShareLinkOptions.Enabled = false;

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _manager.CreateAsync(_owner, _movie, Options()));
    }

    [Fact]
    public async Task CreateAsync_WithoutPublicSharingPermission_Throws()
    {
        _owner.SetPermission(PermissionKind.EnablePublicSharing, false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _manager.CreateAsync(_owner, _movie, Options()));
    }

    [Fact]
    public async Task CreateAsync_ExpiryBeyondMaxLifetime_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _manager.CreateAsync(_owner, _movie, Options(expires: Now.AddDays(31))));
        await Assert.ThrowsAsync<ArgumentException>(() => _manager.CreateAsync(_owner, _movie, new ShareLinkCreateOptions()));
    }

    [Fact]
    public async Task CreateAsync_ExpiryWithinClockSlack_IsAllowed()
    {
        var (shareLink, _) = await _manager.CreateAsync(_owner, _movie, Options(expires: Now.AddDays(30).AddMinutes(30)));

        Assert.NotNull(shareLink.DateExpires);
    }

    [Fact]
    public async Task CreateAsync_InvalidOptions_HasReadableMessage()
    {
        var ex = await Assert.ThrowsAsync<ArgumentException>(() => _manager.CreateAsync(_owner, _movie, new ShareLinkCreateOptions()));

        Assert.Equal("Share links must expire on this server.", ex.Message);
    }

    [Fact]
    public async Task CreateAsync_NoMaxLifetime_AllowsLinksThatNeverExpire()
    {
        _configuration.ShareLinkOptions.MaxLifetimeDays = 0;

        var (shareLink, _) = await _manager.CreateAsync(_owner, _movie, new ShareLinkCreateOptions());

        Assert.Null(shareLink.DateExpires);
    }

    [Fact]
    public async Task CreateAsync_ExpiryInThePast_Throws()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _manager.CreateAsync(_owner, _movie, Options(expires: Now.AddMinutes(-1))));
    }

    [Fact]
    public async Task CreateAsync_PasswordRequiredByServer_Throws()
    {
        _configuration.ShareLinkOptions.RequirePassword = true;

        await Assert.ThrowsAsync<ArgumentException>(() => _manager.CreateAsync(_owner, _movie, Options()));
        await _manager.CreateAsync(_owner, _movie, Options(password: "secret"));
    }

    [Fact]
    public async Task CreateAsync_DownloadWithoutPermission_Throws()
    {
        _owner.SetPermission(PermissionKind.EnableContentDownloading, false);

        await Assert.ThrowsAsync<ArgumentException>(() => _manager.CreateAsync(_owner, _movie, Options(allowDownload: true)));
    }

    [Fact]
    public async Task CreateAsync_InvalidLimits_Throws()
    {
        var zeroPlays = Options();
        zeroPlays.MaxPlays = 0;
        var zeroViewers = Options();
        zeroViewers.MaxConcurrentViewers = 0;

        await Assert.ThrowsAsync<ArgumentException>(() => _manager.CreateAsync(_owner, _movie, zeroPlays));
        await Assert.ThrowsAsync<ArgumentException>(() => _manager.CreateAsync(_owner, _movie, zeroViewers));
    }

    [Fact]
    public async Task RedeemAsync_UnknownToken_ReturnsNotFound()
    {
        var result = await _manager.RedeemAsync("does-not-exist", null, _remoteAddress);

        Assert.Equal(ShareLinkAccessStatus.NotFound, result.Status);
        Assert.Null(result.ViewerToken);
    }

    [Fact]
    public async Task RedeemAsync_ViewerTokenAsLinkToken_ReturnsNotFound()
    {
        var token = await CreateLinkAsync();
        var viewerToken = (await _manager.RedeemAsync(token, null, _remoteAddress)).ViewerToken!;

        var result = await _manager.RedeemAsync(viewerToken, null, _remoteAddress);

        Assert.Equal(ShareLinkAccessStatus.NotFound, result.Status);
    }

    [Fact]
    public async Task RedeemAsync_ValidLink_ReturnsViewerToken()
    {
        var token = await CreateLinkAsync();

        var result = await _manager.RedeemAsync(token, null, _remoteAddress);

        Assert.Equal(ShareLinkAccessStatus.Success, result.Status);
        Assert.True(ShareLinkTokens.IsViewerToken(result.ViewerToken));
    }

    [Fact]
    public async Task RedeemAsync_ExpiredLink_ReturnsExpired()
    {
        var token = await CreateLinkAsync(Options(expires: Now.AddHours(1)));
        _time.Advance(TimeSpan.FromHours(2));

        var result = await _manager.RedeemAsync(token, null, _remoteAddress);

        Assert.Equal(ShareLinkAccessStatus.Expired, result.Status);
    }

    [Fact]
    public async Task RedeemAsync_SharingDisabledAfterCreation_ReturnsUnavailable()
    {
        var token = await CreateLinkAsync();
        _configuration.ShareLinkOptions.Enabled = false;

        var result = await _manager.RedeemAsync(token, null, _remoteAddress);

        Assert.Equal(ShareLinkAccessStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task RedeemAsync_OwnerWithoutRemoteAccess_OnlyWorksOnLocalNetwork()
    {
        var token = await CreateLinkAsync();
        _owner.SetPermission(PermissionKind.EnableRemoteAccess, false);

        var result = await _manager.RedeemAsync(token, null, _remoteAddress);

        Assert.Equal(ShareLinkAccessStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task RedeemAsync_Password_IsChecked()
    {
        var token = await CreateLinkAsync(Options(password: "secret"));

        Assert.Equal(ShareLinkAccessStatus.PasswordRequired, (await _manager.RedeemAsync(token, null, _remoteAddress)).Status);
        Assert.Equal(ShareLinkAccessStatus.InvalidPassword, (await _manager.RedeemAsync(token, "wrong", _remoteAddress)).Status);
        Assert.Equal(ShareLinkAccessStatus.Success, (await _manager.RedeemAsync(token, "secret", _remoteAddress)).Status);
    }

    [Fact]
    public async Task RedeemAsync_TooManyWrongPasswords_LocksLinkForAWhile()
    {
        var token = await CreateLinkAsync(Options(password: "secret"));
        for (var i = 0; i < ShareLinkManager.MaxPasswordFailures; i++)
        {
            await _manager.RedeemAsync(token, "wrong", _remoteAddress);
        }

        Assert.Equal(ShareLinkAccessStatus.TooManyAttempts, (await _manager.RedeemAsync(token, "secret", _remoteAddress)).Status);

        _time.Advance(ShareLinkManager.PasswordFailureWindow);
        Assert.Equal(ShareLinkAccessStatus.Success, (await _manager.RedeemAsync(token, "secret", _remoteAddress)).Status);
    }

    [Fact]
    public async Task ValidateViewerAsync_UnknownToken_ReturnsNotFound()
    {
        var (status, context) = await _manager.ValidateViewerAsync(ShareLinkTokens.CreateViewerToken(), _remoteAddress);

        Assert.Equal(ShareLinkAccessStatus.NotFound, status);
        Assert.Null(context);
    }

    [Fact]
    public async Task ValidateViewerAsync_AfterExpiry_IsRefused()
    {
        var token = await CreateLinkAsync(Options(expires: Now.AddMinutes(30)));
        var viewerToken = (await _manager.RedeemAsync(token, null, _remoteAddress)).ViewerToken!;
        Assert.NotNull((await _manager.ValidateViewerAsync(viewerToken, _remoteAddress)).Context);

        _time.Advance(TimeSpan.FromMinutes(31));

        var (status, context) = await _manager.ValidateViewerAsync(viewerToken, _remoteAddress);
        Assert.Equal(ShareLinkAccessStatus.Expired, status);
        Assert.Null(context);
    }

    [Fact]
    public async Task ValidateViewerAsync_IdleViewer_IsRemoved()
    {
        var token = await CreateLinkAsync();
        var viewerToken = (await _manager.RedeemAsync(token, null, _remoteAddress)).ViewerToken!;

        _time.Advance(ShareLinkManager.ViewerIdleTimeout + TimeSpan.FromMinutes(1));

        Assert.Equal(ShareLinkAccessStatus.NotFound, (await _manager.ValidateViewerAsync(viewerToken, _remoteAddress)).Status);
    }

    [Fact]
    public async Task DeleteAsync_DisconnectsViewers()
    {
        var token = await CreateLinkAsync();
        var viewerToken = (await _manager.RedeemAsync(token, null, _remoteAddress)).ViewerToken!;
        var shareLink = Assert.Single(await _manager.GetAllAsync(null));

        await _manager.DeleteAsync(shareLink);

        Assert.Null((await _manager.ValidateViewerAsync(viewerToken, _remoteAddress)).Context);
        Assert.Equal(ShareLinkAccessStatus.NotFound, (await _manager.RedeemAsync(token, null, _remoteAddress)).Status);
        _transcodeManager.Verify(t => t.KillTranscodingJobs(It.Is<string>(d => d.StartsWith("jfshare-", StringComparison.Ordinal)), null, It.IsAny<Func<string, bool>>()), Times.Once);
    }

    [Fact]
    public async Task RegenerateTokenAsync_InvalidatesOldLinkAndViewers()
    {
        var oldToken = await CreateLinkAsync();
        var viewerToken = (await _manager.RedeemAsync(oldToken, null, _remoteAddress)).ViewerToken!;
        var shareLink = Assert.Single(await _manager.GetAllAsync(null));

        var newToken = await _manager.RegenerateTokenAsync(shareLink);

        Assert.NotEqual(oldToken, newToken);
        Assert.Equal(ShareLinkAccessStatus.NotFound, (await _manager.RedeemAsync(oldToken, null, _remoteAddress)).Status);
        Assert.Null((await _manager.ValidateViewerAsync(viewerToken, _remoteAddress)).Context);
        Assert.Equal(ShareLinkAccessStatus.Success, (await _manager.RedeemAsync(newToken, null, _remoteAddress)).Status);
    }

    [Fact]
    public async Task UpdateAsync_KeepsPasswordUnlessChanged()
    {
        var token = await CreateLinkAsync(Options(password: "secret"));
        var shareLink = Assert.Single(await _manager.GetAllAsync(null));

        var updated = await _manager.UpdateAsync(shareLink, new ShareLinkUpdateOptions { Name = "renamed", DateExpires = Now.AddDays(2) });
        Assert.Equal("renamed", updated.Name);
        Assert.Equal(ShareLinkAccessStatus.PasswordRequired, (await _manager.RedeemAsync(token, null, _remoteAddress)).Status);

        await _manager.UpdateAsync(updated, new ShareLinkUpdateOptions { DateExpires = Now.AddDays(2), RemovePassword = true });
        Assert.Equal(ShareLinkAccessStatus.Success, (await _manager.RedeemAsync(token, null, _remoteAddress)).Status);
    }

    [Fact]
    public async Task StartPlaybackAsync_EnforcesPlayLimit()
    {
        var options = Options();
        options.MaxPlays = 1;
        var token = await CreateLinkAsync(options);
        var first = await RedeemAsync(token);
        var second = await RedeemAsync(token);

        Assert.Equal(ShareLinkAccessStatus.Success, await _manager.StartPlaybackAsync(first, _movie, false));
        Assert.Equal(ShareLinkAccessStatus.PlayLimitReached, await _manager.StartPlaybackAsync(second, _movie, false));
        Assert.Equal(ShareLinkAccessStatus.PlayLimitReached, (await _manager.RedeemAsync(token, null, _remoteAddress)).Status);
    }

    [Fact]
    public async Task StartPlaybackAsync_PlayLimitHoldsUnderParallelRequests()
    {
        var options = Options();
        options.MaxPlays = 3;
        var token = await CreateLinkAsync(options);
        var viewers = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => RedeemAsync(token)));

        var results = await Task.WhenAll(viewers.Select(v => _manager.StartPlaybackAsync(v, _movie, false)));

        Assert.Equal(3, results.Count(r => r == ShareLinkAccessStatus.Success));
        Assert.Equal(3, Assert.Single(await _manager.GetAllAsync(null)).PlayCount);
    }

    [Fact]
    public async Task StartPlaybackAsync_ResumingSameItem_DoesNotCountAnotherPlay()
    {
        var token = await CreateLinkAsync();
        var viewer = await RedeemAsync(token);

        await _manager.StartPlaybackAsync(viewer, _movie, false);
        await _manager.StartPlaybackAsync(viewer, _movie, false);

        Assert.Equal(1, Assert.Single(await _manager.GetAllAsync(null)).PlayCount);
    }

    [Fact]
    public async Task StartPlaybackAsync_EnforcesConcurrentViewerLimit()
    {
        var options = Options();
        options.MaxConcurrentViewers = 1;
        var token = await CreateLinkAsync(options);
        var first = await RedeemAsync(token);
        var second = await RedeemAsync(token);

        Assert.Equal(ShareLinkAccessStatus.Success, await _manager.StartPlaybackAsync(first, _movie, false));
        Assert.Equal(1, _manager.GetActiveViewerCount(first.ShareLink.Id));
        Assert.Equal(ShareLinkAccessStatus.ViewerLimitReached, await _manager.StartPlaybackAsync(second, _movie, false));

        await _manager.StopPlaybackAsync(first);
        Assert.Equal(ShareLinkAccessStatus.Success, await _manager.StartPlaybackAsync(second, _movie, false));
    }

    [Fact]
    public async Task StartPlaybackAsync_ViewerWithoutHeartbeat_FreesItsSlot()
    {
        var options = Options();
        options.MaxConcurrentViewers = 1;
        var token = await CreateLinkAsync(options);
        var first = await RedeemAsync(token);
        var second = await RedeemAsync(token);
        await _manager.StartPlaybackAsync(first, _movie, false);

        _time.Advance(ShareLinkManager.HeartbeatTimeout);

        Assert.False(_manager.Heartbeat(first));
        Assert.Equal(ShareLinkAccessStatus.Success, await _manager.StartPlaybackAsync(second, _movie, false));
    }

    [Fact]
    public async Task AuthorizeMediaRequest_OnlyAllowsTheItemBeingPlayed()
    {
        var token = await CreateLinkAsync();
        var viewer = await RedeemAsync(token);

        Assert.False(_manager.AuthorizeMediaRequest(viewer, _movie.Id, false));

        await _manager.StartPlaybackAsync(viewer, _movie, false);

        Assert.True(_manager.AuthorizeMediaRequest(viewer, _movie.Id, false));
        Assert.False(_manager.AuthorizeMediaRequest(viewer, Guid.NewGuid(), false));
        Assert.False(_manager.AuthorizeMediaRequest(viewer, _movie.Id, true));

        _time.Advance(ShareLinkManager.HeartbeatTimeout);
        Assert.False(_manager.AuthorizeMediaRequest(viewer, _movie.Id, false));
    }

    [Fact]
    public async Task StartPlaybackAsync_Download_RequiresDownloadOption()
    {
        var token = await CreateLinkAsync();
        var viewer = await RedeemAsync(token);

        Assert.Equal(ShareLinkAccessStatus.Forbidden, await _manager.StartPlaybackAsync(viewer, _movie, true));
        Assert.False(_manager.AuthorizeMediaRequest(viewer, _movie.Id, true));
    }

    [Fact]
    public async Task StartPlaybackAsync_Download_GrantsDownloadOfThatItem()
    {
        var token = await CreateLinkAsync(Options(allowDownload: true));
        var viewer = await RedeemAsync(token);

        Assert.Equal(ShareLinkAccessStatus.Success, await _manager.StartPlaybackAsync(viewer, _movie, true));

        Assert.True(_manager.AuthorizeMediaRequest(viewer, _movie.Id, true));
        Assert.False(_manager.AuthorizeMediaRequest(viewer, _movie.Id, false));
    }

    [Fact]
    public async Task StartPlaybackAsync_ItemOutsideShare_IsForbidden()
    {
        var token = await CreateLinkAsync();
        var viewer = await RedeemAsync(token);
        var other = CreateMovie();
        _libraryManager.Setup(l => l.GetItemById(other.Id)).Returns(other);

        Assert.Null(_manager.GetSharedItem(viewer, other.Id));
        Assert.Equal(ShareLinkAccessStatus.Forbidden, await _manager.StartPlaybackAsync(viewer, other, false));
    }

    [Fact]
    public async Task DeleteExpiredAsync_RemovesLinksPastRetention()
    {
        await CreateLinkAsync(Options(expires: Now.AddHours(1)));
        await CreateLinkAsync(Options(expires: Now.AddDays(20)));
        _time.Advance(TimeSpan.FromDays(3));

        Assert.Equal(0, await _manager.DeleteExpiredAsync(TimeSpan.FromDays(7)));

        _time.Advance(TimeSpan.FromDays(5));
        Assert.Equal(1, await _manager.DeleteExpiredAsync(TimeSpan.FromDays(7)));
        Assert.Single(await _manager.GetAllAsync(null));
    }

    [Fact]
    public void IsInScope_EpisodeOfSharedSeries_IsInScope()
    {
        var series = new Series { Id = Guid.NewGuid() };
        var episode = new Episode { Id = Guid.NewGuid(), SeriesId = series.Id, SeasonId = Guid.NewGuid() };
        var otherEpisode = new Episode { Id = Guid.NewGuid(), SeriesId = Guid.NewGuid(), SeasonId = Guid.NewGuid() };

        Assert.True(ShareLinkManager.IsInScope(series, episode));
        Assert.False(ShareLinkManager.IsInScope(series, otherEpisode));
        Assert.False(ShareLinkManager.IsInScope(episode, otherEpisode));
    }

    private static Movie CreateMovie()
    {
        var movie = new Mock<Movie> { CallBase = true };
        movie.Setup(m => m.IsVisibleStandalone(It.IsAny<User>())).Returns(true);
        movie.Setup(m => m.CanDownload()).Returns(true);
        movie.Setup(m => m.SourceType).Returns(SourceType.Library);
        movie.Object.Id = Guid.NewGuid();
        movie.Object.Name = "Movie";
        return movie.Object;
    }

    private ShareLinkCreateOptions Options(DateTime? expires = null, string? password = null, bool allowDownload = false)
        => new()
        {
            DateExpires = expires ?? Now.AddDays(7),
            Password = password,
            AllowDownload = allowDownload
        };

    private async Task<string> CreateLinkAsync(ShareLinkCreateOptions? options = null)
        => (await _manager.CreateAsync(_owner, _movie, options ?? Options())).Token;

    private async Task<ShareLinkViewerContext> RedeemAsync(string token)
    {
        var result = await _manager.RedeemAsync(token, null, _remoteAddress);
        Assert.Equal(ShareLinkAccessStatus.Success, result.Status);
        var (_, context) = await _manager.ValidateViewerAsync(result.ViewerToken!, _remoteAddress);
        return context!;
    }

    private JellyfinDbContext CreateDbContext()
        => new(
            _dbOptions,
            NullLogger<JellyfinDbContext>.Instance,
            new SqliteDatabaseProvider(null!, NullLogger<SqliteDatabaseProvider>.Instance),
            new NoLockBehavior(NullLogger<NoLockBehavior>.Instance));

    private sealed class ManualTimeProvider : TimeProvider
    {
        private DateTimeOffset _now;

        public ManualTimeProvider(DateTimeOffset now)
        {
            _now = now;
        }

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan by) => _now += by;
    }
}
