using Lectern.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lectern.Api.Features.Imports;

public enum ImportSource
{
    Pocket,
    Instapaper,
    Omnivore,
    UrlList,
    Lectern,
}

public enum ImportStatus
{
    Pending,
    Running,
    Completed,
    Failed,
}

public sealed class ImportJob : IUserOwned
{
    public long Id { get; set; }
    public Guid UserId { get; set; }
    public ImportSource Source { get; set; }
    public ImportStatus Status { get; set; } = ImportStatus.Pending;
    public int Total { get; set; }
    public int Processed { get; set; }
    public int Failed { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

internal sealed class ImportJobConfiguration : IEntityTypeConfiguration<ImportJob>
{
    public void Configure(EntityTypeBuilder<ImportJob> builder)
    {
        builder.Property(j => j.Source).HasConversion<string>().HasMaxLength(16);
        builder.Property(j => j.Status).HasConversion<string>().HasMaxLength(16);
    }
}
