using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using Jellyfin.Api.Models.ShareLinkDtos;
using Jellyfin.Extensions.Json;
using MediaBrowser.Controller.ShareLinks;
using MediaBrowser.Model.ShareLinks;
using Xunit;

namespace Jellyfin.Server.Integration.Tests.Controllers;

public sealed class ShareLinksControllerTests : IClassFixture<JellyfinApplicationFactory>
{
    private static string? _accessToken;

    private readonly JellyfinApplicationFactory _factory;
    private readonly JsonSerializerOptions _jsonOptions = JsonDefaults.Options;

    public ShareLinksControllerTests(JellyfinApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Redeem_UnknownToken_ReturnsNotFound()
    {
        var client = _factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "ShareLinks/Redeem",
            new RedeemShareLinkDto { Token = "unknown-token" },
            _jsonOptions,
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<ShareLinkErrorDto>(_jsonOptions, TestContext.Current.CancellationToken);
        Assert.Equal(ShareLinkAccessStatus.NotFound, error!.Status);
    }

    [Fact]
    public async Task ViewerEndpoint_WithoutToken_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();

        using var response = await client.GetAsync("ShareLinks/Viewer", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ViewerEndpoint_WithUnknownViewerToken_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(ShareLinkTokens.CreateViewerToken());

        using var response = await client.GetAsync("ShareLinks/Viewer", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ViewerEndpoint_WithUserToken_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));

        using var response = await client.GetAsync("ShareLinks/Viewer", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task UserEndpoint_WithViewerToken_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(ShareLinkTokens.CreateViewerToken());

        using var response = await client.GetAsync("Users/Me", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousEndpoint_WithViewerToken_StillWorks()
    {
        var client = _factory.CreateClient();

        using var response = await client.GetAsync(
            "System/Info/Public?ApiKey=" + ShareLinkTokens.CreateViewerToken(),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Settings_DisabledByDefault()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));

        var settings = await client.GetFromJsonAsync<ShareLinkServerSettingsDto>("ShareLinks/Settings", _jsonOptions, TestContext.Current.CancellationToken);

        Assert.NotNull(settings);
        Assert.False(settings.Enabled);
        Assert.False(settings.CanCreate);
    }

    [Fact]
    public async Task Create_WhenDisabled_IsForbidden()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));
        var root = await AuthHelper.GetRootFolderDtoAsync(client);

        using var response = await client.PostAsJsonAsync(
            $"Items/{root.Id:N}/ShareLinks",
            new ShareLinkSettingsDto(),
            _jsonOptions,
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task List_WithoutLinks_ReturnsEmpty()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.AddAuthHeader(_accessToken ??= await AuthHelper.CompleteStartupAsync(client));

        var links = await client.GetFromJsonAsync<ShareLinkDto[]>("ShareLinks", _jsonOptions, TestContext.Current.CancellationToken);

        Assert.NotNull(links);
        Assert.Empty(links);
    }

    [Fact]
    public async Task HlsPlaylist_WithUnknownViewerToken_ReturnsUnauthorized()
    {
        var client = _factory.CreateClient();

        using var response = await client.GetAsync(
            "Videos/" + System.Guid.NewGuid().ToString("N") + "/master.m3u8?MediaSourceId=x&ApiKey=" + ShareLinkTokens.CreateViewerToken(),
            TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
