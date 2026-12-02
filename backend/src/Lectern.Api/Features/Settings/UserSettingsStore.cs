using System.Linq.Expressions;
using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace Lectern.Api.Features.Settings;

/// <summary>How the reader shows articles to this user.</summary>
public sealed record ReaderSettings(ReaderTheme Theme, ReaderFont FontFamily, int FontSize, int LineWidth);

/// <summary>The signed-in user's reader settings. Cached in memory: every article opened asks for them.</summary>
public sealed class UserSettingsStore(LecternDbContext db, ICurrentUser currentUser, IMemoryCache cache)
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    private static readonly Expression<Func<UserSettings, ReaderSettings>> ToReaderSettings =
        s => new ReaderSettings(s.Theme, s.FontFamily, s.FontSize, s.LineWidth);

    /// <summary>What a user who never changed anything gets.</summary>
    public static ReaderSettings Defaults { get; } = ToReaderSettings.Compile()(new UserSettings());

    public async Task<ReaderSettings> GetAsync(CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        if (cache.TryGetValue(CacheKey(userId), out ReaderSettings? cached) && cached is not null)
        {
            return cached;
        }

        var settings = await db.UserSettings.Where(s => s.UserId == userId).Select(ToReaderSettings).SingleOrDefaultAsync(cancellationToken)
            ?? Defaults;
        cache.Set(CacheKey(userId), settings, CacheDuration);
        return settings;
    }

    /// <summary>Creates the user's row the first time; afterwards updates it.</summary>
    public async Task SaveAsync(ReaderSettings settings, CancellationToken cancellationToken)
    {
        var userId = currentUser.RequireUserId();
        if (await UpdateAsync(userId, settings, cancellationToken) == 0)
        {
            db.UserSettings.Add(new UserSettings
            {
                UserId = userId,
                Theme = settings.Theme,
                FontFamily = settings.FontFamily,
                FontSize = settings.FontSize,
                LineWidth = settings.LineWidth,
            });
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException error) when (DbErrors.IsDuplicateKey(error))
            {
                // A concurrent request created the row first; the later write wins, as with any update.
                db.ChangeTracker.Clear();
                await UpdateAsync(userId, settings, cancellationToken);
            }
        }

        // Removed rather than replaced, so two concurrent saves can't leave the older one cached.
        cache.Remove(CacheKey(userId));
    }

    /// <summary>The number of rows found (MySqlConnector reports found rows, so unchanged values still count).</summary>
    private Task<int> UpdateAsync(Guid userId, ReaderSettings settings, CancellationToken cancellationToken) =>
        db.UserSettings.Where(s => s.UserId == userId).ExecuteUpdateAsync(
            set => set
                .SetProperty(s => s.Theme, settings.Theme)
                .SetProperty(s => s.FontFamily, settings.FontFamily)
                .SetProperty(s => s.FontSize, settings.FontSize)
                .SetProperty(s => s.LineWidth, settings.LineWidth),
            cancellationToken);

    private static string CacheKey(Guid userId) => $"settings:{userId:N}";
}
