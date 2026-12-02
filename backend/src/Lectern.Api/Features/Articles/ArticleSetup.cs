using System.Threading.RateLimiting;
using Lectern.Api.Features.Auth;
using Microsoft.Extensions.Options;

namespace Lectern.Api.Features.Articles;

/// <summary>Settings from the "Articles" configuration section (environment variables: Articles__SavesPerMinute).</summary>
public sealed class ArticleOptions
{
    public const string Section = "Articles";

    /// <summary>Links one user may save per minute, across the browser and all their API tokens. Bursts up to this many.</summary>
    public int SavesPerMinute { get; set; } = 30;
}

public static class ArticleSetup
{
    public const string SaveRateLimitPolicy = "save";

    public static IServiceCollection AddArticles(this IServiceCollection services)
    {
        services.AddOptions<ArticleOptions>()
            .BindConfiguration(ArticleOptions.Section)
            .Validate(options => options.SavesPerMinute is >= 1 and <= 10_000, "Articles:SavesPerMinute must be between 1 and 10000.")
            .ValidateOnStart();
        services.AddScoped<ArticleSaver>();

        // Per user, not per IP: a token could otherwise flood the fetch queue and delay everyone's articles.
        // Runs after authorization, so the caller is always signed in here.
        services.AddRateLimiter(options => options.AddPolicy(SaveRateLimitPolicy, context =>
        {
            var savesPerMinute = context.RequestServices.GetRequiredService<IOptions<ArticleOptions>>().Value.SavesPerMinute;
            return RateLimitPartition.GetTokenBucketLimiter(
                context.RequestServices.GetRequiredService<ICurrentUser>().RequireUserId(),
                _ => new TokenBucketRateLimiterOptions
                {
                    TokenLimit = savesPerMinute,
                    TokensPerPeriod = 1,
                    ReplenishmentPeriod = TimeSpan.FromMinutes(1) / savesPerMinute,
                    QueueLimit = 0,
                });
        }));
        return services;
    }
}
