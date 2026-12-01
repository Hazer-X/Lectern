namespace Lectern.Fetcher.Http;

public enum FetchErrorCode
{
    /// <summary>A private or otherwise forbidden address, or a scheme other than http/https.</summary>
    Blocked,
    NotFound,
    Timeout,
    TooLarge,
    UnsupportedType,
    TooManyRedirects,

    /// <summary>DNS or connection failure. Transient.</summary>
    Unreachable,

    /// <summary>5xx, 408 or 429. Transient.</summary>
    ServerError,

    /// <summary>Any other non-success status, e.g. 401 or 403.</summary>
    HttpError,
}

public abstract record FetchResult
{
    /// <summary>The raw HTML bytes; <paramref name="Charset"/> is the Content-Type charset, if the server sent one.</summary>
    public sealed record Page(Uri FinalUrl, ReadOnlyMemory<byte> Body, string? Charset) : FetchResult;

    public sealed record Failure(FetchErrorCode Code, string Message) : FetchResult;
}
