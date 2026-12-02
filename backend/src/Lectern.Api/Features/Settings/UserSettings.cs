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

/// <summary>Font families the reader offers; the client maps each to a system font stack.</summary>
public enum ReaderFont
{
    Serif,
    Sans,
    Mono,
}

/// <summary>Ranges the settings endpoint accepts.</summary>
public static class ReaderLimits
{
    public const int MinFontSize = 14;
    public const int MaxFontSize = 32;
    public const int MinLineWidth = 45;
    public const int MaxLineWidth = 90;
}

public sealed class UserSettings : IUserOwned
{
    public Guid UserId { get; set; }
    public ReaderTheme Theme { get; set; } = ReaderTheme.System;
    public ReaderFont FontFamily { get; set; } = ReaderFont.Serif;

    /// <summary>Body text size, in CSS pixels.</summary>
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
        builder.Property(s => s.FontFamily).HasConversion<string>().HasMaxLength(32);
    }
}
