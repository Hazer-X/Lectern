using System.Net;
using System.Net.Sockets;
using System.Text;
using Lectern.Fetcher.Http;

namespace Lectern.Fetcher.Tests.Http;

/// <summary>
/// Fake DNS decides where each host "lives"; the test connector then sends every connection that passed the IP
/// policy to <see cref="TestSite"/> and records the address it was asked to connect to.
/// </summary>
public sealed class SafeHttpClientTests(TestSite site) : IClassFixture<TestSite>, IDisposable
{
    private static readonly Dictionary<string, string[]> Dns = new()
    {
        ["public.test"] = ["93.184.216.34"],
        ["other-public.test"] = ["93.184.216.35"],
        ["private.test"] = ["10.0.0.5"],
        ["metadata.test"] = ["169.254.169.254"],
        ["mixed.test"] = ["93.184.216.34", "127.0.0.1"],
    };

    private readonly List<IPEndPoint> _connections = [];
    private SafeHttpClient? _client;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _client?.Dispose();

    [Theory]
    [InlineData("/article")]
    [InlineData("/xhtml")]
    public async Task PublicHtmlPage_IsDownloaded(string path)
    {
        var page = Assert.IsType<FetchResult.Page>(await FetchAsync($"http://public.test{path}"));

        Assert.Contains(TestSite.ArticleMarker, Encoding.UTF8.GetString(page.Body.Span), StringComparison.Ordinal);
        Assert.Equal(IPAddress.Parse("93.184.216.34"), Assert.Single(_connections).Address);
    }

    [Theory]
    [InlineData("http://private.test/article")]
    [InlineData("http://metadata.test/latest/meta-data/")]
    [InlineData("http://mixed.test/article")]
    [InlineData("http://127.0.0.1/article")]
    [InlineData("http://169.254.169.254/latest/meta-data/")]
    [InlineData("http://[::1]/article")]
    [InlineData("http://[::ffff:127.0.0.1]/article")]
    [InlineData("http://[::ffff:a9fe:a9fe]/article")]
    public async Task InternalAddresses_AreBlocked_BeforeAnyConnection(string url)
    {
        AssertFailure(FetchErrorCode.Blocked, await FetchAsync(url));
        Assert.Empty(_connections);
    }

    [Fact]
    public async Task RedirectToAnInternalAddress_IsBlocked()
    {
        var result = await FetchAsync("http://public.test/redirect?to=http://private.test/article");

        AssertFailure(FetchErrorCode.Blocked, result);
        Assert.All(_connections, endpoint => Assert.Equal(IPAddress.Parse("93.184.216.34"), endpoint.Address));
    }

    [Fact]
    public async Task RedirectToAnotherPublicHost_IsFollowed()
    {
        var page = Assert.IsType<FetchResult.Page>(await FetchAsync("http://public.test/redirect?to=http://other-public.test/article"));

        Assert.Equal(new Uri("http://other-public.test/article"), page.FinalUrl);
    }

    [Theory]
    [InlineData("ftp://public.test/file")]
    [InlineData("file:///etc/passwd")]
    public async Task NonHttpSchemes_AreBlocked(string url)
    {
        AssertFailure(FetchErrorCode.Blocked, await FetchAsync(url));
        Assert.Empty(_connections);
    }

    [Fact]
    public async Task RedirectToANonHttpScheme_IsBlocked()
    {
        AssertFailure(FetchErrorCode.Blocked, await FetchAsync("http://public.test/redirect?to=file:///etc/passwd"));
    }

    [Fact]
    public async Task FiveRedirects_AreFollowed_TheSixthIsRefused()
    {
        Assert.IsType<FetchResult.Page>(await FetchAsync("http://public.test/chain/5"));
        AssertFailure(FetchErrorCode.TooManyRedirects, await FetchAsync("http://public.test/chain/6"));
    }

    [Theory]
    [InlineData("/json")]
    [InlineData("/no-content-type")]
    [InlineData("/unknown-encoding")]
    public async Task NonHtmlOrUndecodableResponses_AreRefused(string path)
    {
        AssertFailure(FetchErrorCode.UnsupportedType, await FetchAsync($"http://public.test{path}"));
    }

    [Theory]
    [InlineData("/big")]
    [InlineData("/big-chunked")]
    [InlineData("/gzip-bomb")]
    public async Task ResponsesOverTheSizeLimit_AreRefused(string path)
    {
        AssertFailure(FetchErrorCode.TooLarge, await FetchAsync($"http://public.test{path}"));
    }

    [Fact]
    public async Task GzipPages_AreDecompressed()
    {
        var page = Assert.IsType<FetchResult.Page>(await FetchAsync("http://public.test/gzip"));

        Assert.Contains(TestSite.ArticleMarker, Encoding.UTF8.GetString(page.Body.Span), StringComparison.Ordinal);
    }

    [Fact]
    public async Task SlowServers_TimeOut()
    {
        var result = await FetchAsync("http://public.test/slow", new FetcherOptions { Timeout = TimeSpan.FromMilliseconds(500) });

        AssertFailure(FetchErrorCode.Timeout, result);
    }

    [Theory]
    [InlineData("/missing", FetchErrorCode.NotFound)]
    [InlineData("/unavailable", FetchErrorCode.ServerError)]
    [InlineData("/forbidden", FetchErrorCode.HttpError)]
    public async Task ErrorStatuses_AreClassified(string path, FetchErrorCode expected)
    {
        AssertFailure(expected, await FetchAsync($"http://public.test{path}"));
    }

    [Fact]
    public async Task UnknownHosts_AreUnreachable()
    {
        AssertFailure(FetchErrorCode.Unreachable, await FetchAsync("http://no-such-host.test/article"));
    }

    [Fact]
    public async Task AllowPrivateNetworks_LetsPrivateHostsThrough()
    {
        var result = await FetchAsync("http://private.test/article", new FetcherOptions { AllowPrivateNetworks = true });

        Assert.IsType<FetchResult.Page>(result);
        Assert.Equal(IPAddress.Parse("10.0.0.5"), Assert.Single(_connections).Address);
    }

    private Task<FetchResult> FetchAsync(string url, FetcherOptions? options = null)
    {
        _client?.Dispose();
        _client = new SafeHttpClient(options ?? new FetcherOptions(), new FakeDns(), ConnectToTestSite);
        return _client.GetHtmlAsync(new Uri(url), Ct);
    }

    private ValueTask<Stream> ConnectToTestSite(IPEndPoint endpoint, CancellationToken cancellationToken)
    {
        _connections.Add(endpoint);
        return SafeConnector.ConnectSocket(new IPEndPoint(IPAddress.Loopback, site.Port), cancellationToken);
    }

    private static void AssertFailure(FetchErrorCode expected, FetchResult result) =>
        Assert.Equal(expected, Assert.IsType<FetchResult.Failure>(result).Code);

    private sealed class FakeDns : IDnsResolver
    {
        public Task<IPAddress[]> ResolveAsync(string host, CancellationToken cancellationToken) =>
            Dns.TryGetValue(host, out var addresses)
                ? Task.FromResult(addresses.Select(IPAddress.Parse).ToArray())
                : Task.FromException<IPAddress[]>(new SocketException((int)SocketError.HostNotFound));
    }
}
