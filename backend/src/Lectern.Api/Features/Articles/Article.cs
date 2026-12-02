using Lectern.Api.Data;
using Lectern.Api.Features.Imports;
using Lectern.Api.Features.Tags;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lectern.Api.Features.Articles;

public enum ArticleStatus
{
    Pending,
    Fetching,
    Ready,
    Failed,
}

/// <summary>Column sizes of <see cref="Article"/>, shared by the mapping and the code that fills the columns.</summary>
public static class ArticleLimits
{
    public const int Url = UrlNormalizer.MaxLength;
    public const int Title = 512;
    public const int Byline = 256;
    public const int SiteName = 256;
    public const int Excerpt = 1024;
    public const int Language = 16;
    public const int FailureReason = 512;

    /// <summary>Cuts to <paramref name="max"/> UTF-16 units without splitting a surrogate pair.</summary>
    public static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..(char.IsHighSurrogate(text[max - 1]) ? max - 1 : max)];
}

public sealed class Article : IUserOwned
{
    public long Id { get; set; }
    public Guid UserId { get; set; }

    public required string Url { get; set; }
    public string? CanonicalUrl { get; set; }

    /// <summary>SHA-256 of the normalized URL. Unique per user, so saving the same link twice finds the existing article.</summary>
    public required byte[] UrlHash { get; set; }

    public string? Title { get; set; }
    public string? Byline { get; set; }
    public string? SiteName { get; set; }
    public string? Excerpt { get; set; }
    public string? LeadImageUrl { get; set; }
    public int? WordCount { get; set; }
    public int? ReadingMinutes { get; set; }
    public string? Language { get; set; }
    public DateTimeOffset? PublishedAt { get; set; }
    public DateTimeOffset SavedAt { get; set; }

    // Fetch queue state (claimed by FetchQueueWorker).
    public ArticleStatus Status { get; set; } = ArticleStatus.Pending;
    public string? FailureReason { get; set; }
    public int FetchAttempts { get; set; }
    public DateTimeOffset? NextAttemptAt { get; set; }

    public bool IsArchived { get; set; }
    public bool IsFavorite { get; set; }
    public double ProgressPercent { get; set; }
    public DateTimeOffset? LastReadAt { get; set; }

    public long? ImportJobId { get; set; }

    /// <summary>The body lives in its own table so list queries never load it.</summary>
    public ArticleContent? Content { get; set; }

    public ICollection<ArticleTag> ArticleTags { get; } = [];
}

public sealed class ArticleContent : IUserOwned
{
    public long ArticleId { get; set; }
    public Guid UserId { get; set; }

    /// <summary>Sanitized article HTML.</summary>
    public required string Html { get; set; }

    /// <summary>Title, byline and plain text, indexed with FULLTEXT for search.</summary>
    public required string SearchText { get; set; }

    public Article? Article { get; set; }
}

internal sealed class ArticleConfiguration : IEntityTypeConfiguration<Article>
{
    public void Configure(EntityTypeBuilder<Article> builder)
    {
        builder.Property(a => a.Url).HasMaxLength(ArticleLimits.Url);
        builder.Property(a => a.CanonicalUrl).HasMaxLength(ArticleLimits.Url);
        builder.Property(a => a.UrlHash).HasMaxLength(32).IsFixedLength();
        builder.Property(a => a.Title).HasMaxLength(ArticleLimits.Title);
        builder.Property(a => a.Byline).HasMaxLength(ArticleLimits.Byline);
        builder.Property(a => a.SiteName).HasMaxLength(ArticleLimits.SiteName);
        builder.Property(a => a.Excerpt).HasMaxLength(ArticleLimits.Excerpt);
        builder.Property(a => a.LeadImageUrl).HasMaxLength(ArticleLimits.Url);
        builder.Property(a => a.Language).HasMaxLength(ArticleLimits.Language);
        builder.Property(a => a.Status).HasConversion<string>().HasMaxLength(16);
        builder.Property(a => a.FailureReason).HasMaxLength(ArticleLimits.FailureReason);

        // Target for the composite foreign keys of child tables: a child row can only point at its own user's article.
        builder.HasAlternateKey(a => new { a.UserId, a.Id });

        builder.HasIndex(a => new { a.UserId, a.UrlHash }).IsUnique();
        builder.HasIndex(a => new { a.UserId, a.IsArchived, a.SavedAt, a.Id });
        builder.HasIndex(a => new { a.UserId, a.IsFavorite });
        builder.HasIndex(a => new { a.Status, a.NextAttemptAt });

        // Not composite like the others: SET NULL on a key that includes UserId would also null UserId.
        // The server sets ImportJobId itself, never from a request.
        builder.HasOne<ImportJob>().WithMany().HasForeignKey(a => a.ImportJobId).OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class ArticleContentConfiguration : IEntityTypeConfiguration<ArticleContent>
{
    public void Configure(EntityTypeBuilder<ArticleContent> builder)
    {
        builder.HasKey(c => c.ArticleId);
        // Without an explicit type, an indexed string column maps to varchar(255).
        builder.Property(c => c.SearchText).HasColumnType("longtext");
        builder.HasIndex(c => c.SearchText).IsFullText();

        builder.HasOne(c => c.Article)
            .WithOne(a => a.Content)
            .HasForeignKey<ArticleContent>(c => new { c.UserId, c.ArticleId })
            .HasPrincipalKey<Article>(a => new { a.UserId, a.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
