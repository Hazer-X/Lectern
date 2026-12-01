using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lectern.Api.Features.Highlights;

public sealed class Highlight : IUserOwned
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public long ArticleId { get; set; }

    /// <summary>The highlighted text plus a little surrounding text, so it can be re-anchored if offsets drift.</summary>
    public required string Quote { get; set; }
    public string? Prefix { get; set; }
    public string? Suffix { get; set; }
    public int StartOffset { get; set; }
    public int EndOffset { get; set; }

    public string? Note { get; set; }
    public required string Color { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class HighlightConfiguration : IEntityTypeConfiguration<Highlight>
{
    public void Configure(EntityTypeBuilder<Highlight> builder)
    {
        // TEXT is stored off-row: two 10k-char utf8mb4 VARCHARs would exceed MariaDB's 64 KB row limit.
        // The 10,000-character limit is enforced by request validation.
        builder.Property(h => h.Quote).HasColumnType("text");
        builder.Property(h => h.Prefix).HasMaxLength(256);
        builder.Property(h => h.Suffix).HasMaxLength(256);
        builder.Property(h => h.Note).HasColumnType("text");
        builder.Property(h => h.Color).HasMaxLength(16);

        builder.HasOne<Article>()
            .WithMany()
            .HasForeignKey(h => new { h.UserId, h.ArticleId })
            .HasPrincipalKey(a => new { a.UserId, a.Id })
            .OnDelete(DeleteBehavior.Cascade);
    }
}
