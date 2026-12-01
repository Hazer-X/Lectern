namespace Lectern.Fetcher.Http;

/// <summary>The "Fetcher" configuration section (environment variables Fetcher__AllowPrivateNetworks, ...).</summary>
public sealed class FetcherOptions
{
    /// <summary>Lets self-hosters save pages from their own network. Loopback and link-local stay blocked.</summary>
    public bool AllowPrivateNetworks { get; set; }

    /// <summary>For the whole fetch, including redirects and reading the body.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Applies to both the downloaded and the decompressed size.</summary>
    public long MaxBytes { get; set; } = 5 * 1024 * 1024;

    public int MaxRedirects { get; set; } = 5;
    public int MaxConcurrentFetches { get; set; } = 8;
    public int MaxConnectionsPerHost { get; set; } = 2;
}
