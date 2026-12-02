using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;

namespace Lectern.Fetcher.Http;

/// <summary>Downloads HTML pages while enforcing the SSRF, redirect, size, time and content-type rules.</summary>
public sealed class SafeHttpClient : IDisposable
{
    private static readonly string[] HtmlMediaTypes = ["text/html", "application/xhtml+xml"];
    private static readonly string[] SupportedEncodings = ["gzip", "deflate", "br", "identity"];

    private readonly FetcherOptions _options;
    private readonly HttpClient _client;
    private readonly SemaphoreSlim _concurrency;

    public SafeHttpClient(FetcherOptions options, IDnsResolver resolver, CheckedAddressConnector connect)
    {
        _options = options;
        _concurrency = new SemaphoreSlim(options.MaxConcurrentFetches, options.MaxConcurrentFetches);
        var connector = new SafeConnector(resolver, options.AllowPrivateNetworks, connect);
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = connector.ConnectAsync,
            AllowAutoRedirect = false,
            UseProxy = false,
            UseCookies = false,
            // Decompressed by ResponseBody instead, so the decompressed size is capped too.
            AutomaticDecompression = DecompressionMethods.None,
            MaxConnectionsPerServer = options.MaxConnectionsPerHost,
            ConnectTimeout = options.Timeout,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        };
        _client = new HttpClient(handler) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Lectern", "1.0"));
        _client.DefaultRequestHeaders.Accept.ParseAdd("text/html, application/xhtml+xml;q=0.9");
        _client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate, br");
    }

    public async Task<FetchResult> GetHtmlAsync(Uri url, CancellationToken cancellationToken)
    {
        await _concurrency.WaitAsync(cancellationToken);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.Timeout);
        try
        {
            return await FollowAsync(url, timeout.Token);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(FetchErrorCode.Timeout, $"No complete response within {_options.Timeout.TotalSeconds:0} seconds.");
        }
        catch (HttpRequestException error) when (Find<BlockedAddressException>(error) is { } blocked)
        {
            return Fail(FetchErrorCode.Blocked, blocked.Message);
        }
        catch (HttpRequestException error)
        {
            return Fail(FetchErrorCode.Unreachable, error.Message);
        }
        catch (ResponseTooLargeException error)
        {
            return Fail(FetchErrorCode.TooLarge, error.Message);
        }
        catch (InvalidDataException error)
        {
            return Fail(FetchErrorCode.UnsupportedType, $"The compressed response is corrupt: {error.Message}");
        }
        catch (IOException error)
        {
            // A connection dropped while the body was being read (HttpIOException is an IOException).
            return Fail(FetchErrorCode.Unreachable, error.Message);
        }
        finally
        {
            _concurrency.Release();
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _concurrency.Dispose();
    }

    private async Task<FetchResult> FollowAsync(Uri url, CancellationToken cancellationToken)
    {
        var current = url;
        for (var redirects = 0; ; redirects++)
        {
            if (!current.IsAbsoluteUri || current.Scheme is not ("http" or "https"))
            {
                return Fail(FetchErrorCode.Blocked, "Only http and https links can be saved.");
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, current);
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (IsRedirect(response.StatusCode))
            {
                if (redirects == _options.MaxRedirects)
                {
                    return Fail(FetchErrorCode.TooManyRedirects, $"More than {_options.MaxRedirects} redirects.");
                }

                if (response.Headers.Location is not { } location || !Uri.TryCreate(current, location, out var next))
                {
                    return Fail(FetchErrorCode.HttpError, "A redirect without a usable Location header.");
                }

                current = next;
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                return StatusFailure(response.StatusCode);
            }

            var contentType = response.Content.Headers.ContentType;
            if (contentType?.MediaType is not { } mediaType || !HtmlMediaTypes.Contains(mediaType, StringComparer.OrdinalIgnoreCase))
            {
                return Fail(FetchErrorCode.UnsupportedType, $"Not an HTML page ({contentType?.MediaType ?? "no content type"}).");
            }

            if (response.Content.Headers.ContentLength > _options.MaxBytes)
            {
                return Fail(FetchErrorCode.TooLarge, $"The page is larger than {_options.MaxBytes} bytes.");
            }

            var encoding = response.Content.Headers.ContentEncoding;
            if (encoding.Count > 1 || encoding.Any(e => !SupportedEncodings.Contains(e, StringComparer.OrdinalIgnoreCase)))
            {
                return Fail(FetchErrorCode.UnsupportedType, $"Unsupported Content-Encoding '{string.Join(", ", encoding)}'.");
            }

            var body = await ReadBodyAsync(response.Content, cancellationToken);
            return new FetchResult.Page(current, body, contentType.CharSet);
        }
    }

    /// <summary>Caps the bytes received and, separately, the bytes after decompression (so zip bombs stop early).</summary>
    private async Task<byte[]> ReadBodyAsync(HttpContent content, CancellationToken cancellationToken)
    {
        var received = new LimitedReadStream(await content.ReadAsStreamAsync(cancellationToken), _options.MaxBytes);
        await using var decoded = new LimitedReadStream(Decompress(received, content.Headers.ContentEncoding), _options.MaxBytes);
        using var buffer = new MemoryStream();
        await decoded.CopyToAsync(buffer, cancellationToken);
        return buffer.ToArray();
    }

    /// <summary>Only sees encodings that passed the <see cref="SupportedEncodings"/> check.</summary>
    private static Stream Decompress(Stream stream, ICollection<string> contentEncoding) =>
        contentEncoding.SingleOrDefault()?.ToUpperInvariant() switch
        {
            "GZIP" => new GZipStream(stream, CompressionMode.Decompress),
            "DEFLATE" => new ZLibStream(stream, CompressionMode.Decompress),
            "BR" => new BrotliStream(stream, CompressionMode.Decompress),
            _ => stream,
        };

    private static bool IsRedirect(HttpStatusCode status) => status is HttpStatusCode.MovedPermanently or HttpStatusCode.Found
        or HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect;

    private static FetchResult.Failure StatusFailure(HttpStatusCode status) => status switch
    {
        HttpStatusCode.NotFound or HttpStatusCode.Gone => Fail(FetchErrorCode.NotFound, $"The page was not found ({(int)status})."),
        HttpStatusCode.RequestTimeout or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError =>
            Fail(FetchErrorCode.ServerError, $"The site answered {(int)status}; try again later."),
        _ => Fail(FetchErrorCode.HttpError, $"The site refused the request ({(int)status})."),
    };

    private static FetchResult.Failure Fail(FetchErrorCode code, string message) => new(code, message);

    private static T? Find<T>(Exception error) where T : Exception
    {
        for (Exception? current = error; current is not null; current = current.InnerException)
        {
            if (current is T match)
            {
                return match;
            }
        }

        return null;
    }
}
