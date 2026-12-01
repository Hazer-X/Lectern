using Lectern.Api.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Lectern.Api.Features.Settings;

public enum ReaderTheme
{
    System,
    Light,
    Dark,
    Sepia,
}

public sealed class UserSettings : IUserOwned
{
    public Guid UserId { get; set; }
    public ReaderTheme Theme { get; set; } = ReaderTheme.System;
    public string FontFamily { get; set; } = "serif";
    public int FontSize { get; set; } = 18;

    /// <summary>Maximum line length, in characters.</summary>
    public int LineWidth { get; set; } = 70;
}

internal sealed class UserSettingsConfiguration : IEntityTypeConfiguration<UserSettings>
{
    public void Configure(EntityTypeBuilder<UserSettings> builder)
    {
        builder.HasKey(s => s.UserId);
        builder.Property(s => s.Theme).HasConversion<string>().HasMaxLength(16);
        builder.Property(s => s.FontFamily).HasMaxLength(32);
    }
}
