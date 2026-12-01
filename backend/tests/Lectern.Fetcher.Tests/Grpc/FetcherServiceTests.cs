using Grpc.Health.V1;
using Grpc.Net.Client;
using Lectern.Contracts.Fetcher;
using Lectern.Fetcher.Http;
using Lectern.Fetcher.Tests.Http;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using FetchErrorCode = Lectern.Contracts.Fetcher.FetchErrorCode;
using FetcherClient = Lectern.Contracts.Fetcher.Fetcher.FetcherClient;

namespace Lectern.Fetcher.Tests.Grpc;

/// <summary>The gRPC contract, end to end: the real Fetcher app in memory, on the fake network.</summary>
public sealed class FetcherServiceTests : IClassFixture<TestSite>, IDisposable
{
    private readonly WebApplicationFactory<Program> _factory;
    private readonly GrpcChannel _channel;

    public FetcherServiceTests(TestSite site)
    {
        var network = new TestNetwork(site);
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton(network.Dns);
            services.AddSingleton<CheckedAddressConnector>(network.ConnectAsync);
        }));
        _channel = GrpcChannel.ForAddress(_factory.Server.BaseAddress, new GrpcChannelOptions { HttpHandler = _factory.Server.CreateHandler() });
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _channel.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task Fetch_ReturnsTheSanitizedArticle()
    {
        var response = await FetchAsync("http://public.test/blog-post");

        Assert.Equal(FetchResponse.ResultOneofCase.Article, response.ResultCase);
        var article = response.Article;
        Assert.Equal("http://public.test/blog-post", article.FinalUrl);
        Assert.Equal("Growing tomatoes on a small balcony", article.Title);
        Assert.Equal("Mira Holt", article.Byline);
        Assert.Equal("https://green-corner.example/posts/balcony-tomatoes", article.CanonicalUrl);
        Assert.Equal(new DateTimeOffset(2024, 5, 14, 9, 30, 0, TimeSpan.Zero), article.PublishedAt.ToDateTimeOffset());
        Assert.Contains("a deep pot and a little patience", article.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", article.Html, StringComparison.OrdinalIgnoreCase);
        Assert.InRange(article.WordCount, 250, 400);
        Assert.True(article.ReadingMinutes >= 1);
    }

    [Theory]
    [InlineData("http://private.test/blog-post", FetchErrorCode.Blocked, false)]
    [InlineData("http://public.test/missing", FetchErrorCode.NotFound, false)]
    [InlineData("http://public.test/unavailable", FetchErrorCode.ServerError, true)]
    [InlineData("http://no-such-host.test/", FetchErrorCode.Unreachable, true)]
    [InlineData("http://public.test/json", FetchErrorCode.UnsupportedType, false)]
    [InlineData("http://public.test/article", FetchErrorCode.Unextractable, false)]
    [InlineData("not a url", FetchErrorCode.InvalidUrl, false)]
    public async Task Fetch_ReportsTypedErrors_WithTheirRetryHint(string url, FetchErrorCode expected, bool transient)
    {
        var response = await FetchAsync(url);

        Assert.Equal(FetchResponse.ResultOneofCase.Error, response.ResultCase);
        Assert.Equal(expected, response.Error.Code);
        Assert.Equal(transient, response.Error.Transient);
        Assert.False(string.IsNullOrWhiteSpace(response.Error.Message));
    }

    [Fact]
    public async Task HealthService_ReportsServing()
    {
        var reply = await new Health.HealthClient(_channel).CheckAsync(new HealthCheckRequest(), cancellationToken: Ct);

        Assert.Equal(HealthCheckResponse.Types.ServingStatus.Serving, reply.Status);
    }

    private Task<FetchResponse> FetchAsync(string url) =>
        new FetcherClient(_channel).FetchAsync(new FetchRequest { Url = url }, cancellationToken: Ct).ResponseAsync;
}
