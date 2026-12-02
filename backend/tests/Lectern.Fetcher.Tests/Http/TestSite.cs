using System.IO.Compression;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Lectern.Fetcher.Tests.Http;

/// <summary>A real HTTP server on loopback that plays every kind of website the Fetcher must cope with.</summary>
public sealed class TestSite : IAsyncLifetime
{
    public const string ArticleMarker = "The quick brown fox";
    private const string Html = "text/html; charset=utf-8";

    private static readonly byte[] ArticleBytes = Encoding.UTF8.GetBytes($"<html><body><p>{ArticleMarker}</p></body></html>");

    // 50 MB of zeros compress to about 50 KB: a classic decompression bomb.
    private static readonly byte[] GzipBomb = Gzip(new byte[50 * 1024 * 1024]);

    private WebApplication? _app;

    public int Port { get; private set; }

    public async ValueTask InitializeAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        _app = builder.Build();

        _app.MapGet("/article", () => Results.Bytes(ArticleBytes, Html));
        _app.MapGet("/blog-post", () =>
            Results.Bytes(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blog-post.html")), Html));
        _app.MapGet("/xhtml", () => Results.Bytes(ArticleBytes, "application/xhtml+xml"));
        _app.MapGet("/json", () => Results.Text("{}", "application/json"));
        _app.MapGet("/no-content-type", async (HttpContext context) => await context.Response.Body.WriteAsync(ArticleBytes));
        _app.MapGet("/missing", () => Results.NotFound());
        _app.MapGet("/unavailable", () => Results.StatusCode(StatusCodes.Status503ServiceUnavailable));
        _app.MapGet("/forbidden", () => Results.StatusCode(StatusCodes.Status403Forbidden));
        _app.MapGet("/redirect", (string to) => Results.Redirect(to));
        _app.MapGet("/chain/{remaining:int}", (int remaining) =>
            remaining == 0 ? Results.Bytes(ArticleBytes, Html) : Results.Redirect($"/chain/{remaining - 1}"));
        _app.MapGet("/big", () => Results.Bytes(new byte[6 * 1024 * 1024], Html));
        _app.MapGet("/big-chunked", async (HttpContext context) =>
        {
            context.Response.ContentType = Html;
            var chunk = new byte[64 * 1024];
            for (var i = 0; i < 100; i++)
            {
                await context.Response.Body.WriteAsync(chunk, context.RequestAborted);
            }
        });
        _app.MapGet("/gzip", (HttpContext context) => Compressed(context, Gzip(ArticleBytes)));
        _app.MapGet("/gzip-bomb", (HttpContext context) => Compressed(context, GzipBomb));
        _app.MapGet("/unknown-encoding", (HttpContext context) =>
        {
            context.Response.Headers.ContentEncoding = "zstd";
            return Results.Bytes(ArticleBytes, Html);
        });
        _app.MapGet("/cut-off", async (HttpContext context) =>
        {
            // Promises more than it sends, then drops the connection mid-body.
            context.Response.ContentType = Html;
            context.Response.ContentLength = 10_000;
            await context.Response.Body.WriteAsync(ArticleBytes, context.RequestAborted);
            await context.Response.Body.FlushAsync(context.RequestAborted);
            context.Abort();
        });
        _app.MapGet("/bad-location", (HttpContext context) =>
        {
            context.Response.StatusCode = StatusCodes.Status302Found;
            context.Response.Headers.Location = "http://[not-an-address";
        });
        _app.MapGet("/slow", async (HttpContext context) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), context.RequestAborted);
            return Results.Bytes(ArticleBytes, Html);
        });

        await _app.StartAsync();
        var address = _app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        Port = new Uri(address).Port;
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
        {
            await _app.DisposeAsync();
        }
    }

    private static IResult Compressed(HttpContext context, byte[] body)
    {
        context.Response.Headers.ContentEncoding = "gzip";
        return Results.Bytes(body, Html);
    }

    private static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.SmallestSize))
        {
            gzip.Write(data);
        }

        return output.ToArray();
    }
}
