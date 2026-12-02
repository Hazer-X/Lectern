using System.Net;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.StaticFiles;

namespace Lectern.Api;

/// <summary>Reverse-proxy trust settings ("ForwardedHeaders" section).</summary>
public sealed class ForwardedHeadersSettings
{
    public const string Section = "ForwardedHeaders";

    /// <summary>Trust X-Forwarded-For and X-Forwarded-Proto from any proxy (useful behind a Docker reverse proxy).</summary>
    public bool TrustAllProxies { get; set; }

    /// <summary>Maximum number of proxy hops to unwrap from X-Forwarded-For.</summary>
    public int ForwardLimit { get; set; } = 1;

    /// <summary>Specific reverse-proxy IP addresses to trust in addition to loopback.</summary>
    public string[] KnownProxies { get; set; } = [];

    /// <summary>CIDR ranges (e.g. "172.16.0.0/12") of trusted reverse proxies.</summary>
    public string[] KnownNetworks { get; set; } = [];
}

/// <summary>Data protection key persistence ("DataProtection" section).</summary>
public sealed class DataProtectionSettings
{
    public const string Section = "DataProtection";

    /// <summary>Directory to persist ASP.NET Core DataProtection keys so sessions and anti-forgery survive restarts.</summary>
    public string? KeysPath { get; set; }
}

/// <summary>Reverse-proxy headers, DataProtection key persistence and static SPA hosting.</summary>
public static class HostingSetup
{
    private const string ImmutableAssetsCacheControl = "public, max-age=31536000, immutable";
    private const string RevalidateCacheControl = "no-cache";

    public static IServiceCollection AddLecternHosting(this IServiceCollection services, IConfiguration configuration)
    {
        var forwarded = configuration.GetSection(ForwardedHeadersSettings.Section).Get<ForwardedHeadersSettings>()
            ?? new ForwardedHeadersSettings();

        if (forwarded.ForwardLimit < 1)
        {
            throw new InvalidOperationException("ForwardedHeaders:ForwardLimit must be at least 1.");
        }

        services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.ForwardLimit = forwarded.ForwardLimit;

            if (forwarded.TrustAllProxies)
            {
                options.KnownProxies.Clear();
                options.KnownIPNetworks.Clear();
                return;
            }

            foreach (var proxy in forwarded.KnownProxies)
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }

            foreach (var network in forwarded.KnownNetworks)
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });

        var dataProtection = services.AddDataProtection().SetApplicationName("Lectern");
        var keysPath = configuration.GetSection(DataProtectionSettings.Section).Get<DataProtectionSettings>()?.KeysPath;
        if (!string.IsNullOrWhiteSpace(keysPath))
        {
            Directory.CreateDirectory(keysPath);
            dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
        }

        return services;
    }

    public static WebApplication UseLecternStaticFiles(this WebApplication app)
    {
        if (!HasBuiltSpa(app.Environment))
        {
            return app;
        }

        app.UseStaticFiles(new StaticFileOptions
        {
            OnPrepareResponse = ApplyStaticCacheHeaders,
        });
        return app;
    }

    public static void MapLecternSpaFallback(this WebApplication app)
    {
        if (!HasBuiltSpa(app.Environment))
        {
            return;
        }

        // Unknown API paths stay under the fallback auth policy and never fall through to index.html.
        app.Map("/api/{**slug}", () => Results.NotFound()).ExcludeFromDescription();
        app.MapFallbackToFile("index.html", new StaticFileOptions
        {
            OnPrepareResponse = static context =>
                context.Context.Response.Headers.CacheControl = RevalidateCacheControl,
        }).AllowAnonymous();
    }

    private static bool HasBuiltSpa(IWebHostEnvironment environment) =>
        !string.IsNullOrEmpty(environment.WebRootPath)
        && File.Exists(Path.Combine(environment.WebRootPath, "index.html"));

    private static void ApplyStaticCacheHeaders(StaticFileResponseContext context)
    {
        var path = context.Context.Request.Path.Value ?? string.Empty;
        if (path.StartsWith("/assets/", StringComparison.Ordinal))
        {
            context.Context.Response.Headers.CacheControl = ImmutableAssetsCacheControl;
        }
        else if (path.Equals("/index.html", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/sw.js", StringComparison.OrdinalIgnoreCase)
            || path.Equals("/manifest.webmanifest", StringComparison.OrdinalIgnoreCase))
        {
            context.Context.Response.Headers.CacheControl = RevalidateCacheControl;
        }
    }
}
