using System.Security.Cryptography;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Highlights;
using Lectern.Api.Features.Imports;
using Lectern.Api.Features.Settings;
using Lectern.Api.Features.Tags;
using Lectern.Api.Features.Tokens;

namespace Lectern.Api.Tests.Data;

internal static class TestData
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static async Task<Guid> CreateUserAsync(MariaDbFixture database)
    {
        var id = Guid.NewGuid();
        await using var db = database.CreateContext(userId: null);
        db.Users.Add(new AppUser { Id = id, UserName = $"user-{id:N}" });
        await db.SaveChangesAsync(Ct);
        return id;
    }

    /// <summary>An unsaved article for <paramref name="url"/>, normalized and hashed exactly like a real save.</summary>
    public static Article NewArticle(Guid userId, string url)
    {
        var normalized = UrlNormalizer.Normalize(url) ?? throw new ArgumentException($"Not a usable link: {url}", nameof(url));
        return new Article
        {
            UserId = userId,
            Url = normalized.AbsoluteUri,
            UrlHash = UrlNormalizer.Hash(normalized),
            SavedAt = DateTimeOffset.UtcNow,
        };
    }

    /// <summary>An unsaved, fetched article with <paramref name="html"/> as its body.</summary>
    public static Article NewFetchedArticle(Guid userId, string html, string? url = null)
    {
        var article = NewArticle(userId, url ?? $"https://example.com/{Guid.NewGuid():N}");
        article.Status = ArticleStatus.Ready;
        article.Title = "A post";
        article.Content = new ArticleContent { UserId = userId, Html = html, SearchText = "A post" };
        return article;
    }

    /// <summary>Saves exactly one row of every user-owned entity type for <paramref name="userId"/>.</summary>
    public static async Task SeedOneOfEachAsync(MariaDbFixture database, Guid userId)
    {
        await using var db = database.CreateContext(userId);

        var importJob = new ImportJob { UserId = userId, Source = ImportSource.Pocket, CreatedAt = DateTimeOffset.UtcNow };
        var article = NewArticle(userId, $"https://example.com/{Guid.NewGuid():N}");
        var tag = new Tag { UserId = userId, Name = "reading" };
        db.AddRange(importJob, article, tag, new UserSettings { UserId = userId });
        db.ApiTokens.Add(new ApiToken
        {
            UserId = userId,
            Name = "bookmarklet",
            TokenHash = RandomNumberGenerator.GetBytes(32),
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(Ct);

        article.ImportJobId = importJob.Id;
        db.ArticleContents.Add(new ArticleContent { UserId = userId, ArticleId = article.Id, Html = "<p>Hi</p>", SearchText = "Hi" });
        db.ArticleTags.Add(new ArticleTag { UserId = userId, ArticleId = article.Id, TagId = tag.Id });
        db.Highlights.Add(new Highlight
        {
            UserId = userId,
            ArticleId = article.Id,
            Quote = "Hi",
            Color = HighlightColor.Yellow,
            EndOffset = 2,
            CreatedAt = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(Ct);
    }
}
