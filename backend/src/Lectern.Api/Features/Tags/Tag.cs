using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lectern.Api.Features.Tags;

public sealed class Tag : IUserOwned
{
    public const int MaxNameLength = 64;

    public long Id { get; set; }
    public Guid UserId { get; set; }
    public required string Name { get; set; }

    /// <summary>Trimmed; null if empty, too long or containing control characters.</summary>
    public static string? CleanName(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxNameLength || trimmed.Any(char.IsControl) ? null : trimmed;
    }
}

public sealed class ArticleTag : IUserOwned
{
    public Guid UserId { get; set; }
    public long ArticleId { get; set; }
    public long TagId { get; set; }

    public Tag? Tag { get; set; }
}

internal sealed class TagConfiguration : IEntityTypeConfiguration<Tag>
{
    public void Configure(EntityTypeBuilder<Tag> builder)
    {
        builder.Property(t => t.Name).HasMaxLength(Tag.MaxNameLength);
        builder.HasAlternateKey(t => new { t.UserId, t.Id });
        builder.HasIndex(t => new { t.UserId, t.Name }).IsUnique();
    }
}

internal sealed class ArticleTagConfiguration : IEntityTypeConfiguration<ArticleTag>
{
    public void Configure(EntityTypeBuilder<ArticleTag> builder)
    {
        builder.HasKey(at => new { at.ArticleId, at.TagId });

        // Composite keys include UserId, so the database refuses to link one user's article to another user's tag.
        builder.HasOne<Article>()
            .WithMany(a => a.ArticleTags)
            .HasForeignKey(at => new { at.UserId, at.ArticleId })
            .HasPrincipalKey(a => new { a.UserId, a.Id })
            .OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(at => at.Tag)
            .WithMany()
            .HasForeignKey(at => new { at.UserId, at.TagId })
            .HasPrincipalKey(t => new { t.UserId, t.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
