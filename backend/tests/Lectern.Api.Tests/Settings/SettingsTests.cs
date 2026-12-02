using System.Data.Common;
using System.Net;
using System.Text.Json;
using Lectern.Api.Data;
using Lectern.Api.Features.Settings;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using static Lectern.Api.Features.Settings.SettingsEndpoints;

namespace Lectern.Api.Tests.Settings;

public sealed class SettingsTests(MariaDbFixture database)
{
    private static readonly SaveSettingsRequest Dark = new(ReaderTheme.Dark, ReaderFont.Sans, 20, 60);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ANewUser_GetsTheDefaults()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        Assert.Equal(UserSettingsStore.Defaults, await GetAsync(alice));
        Assert.Equal(new ReaderSettings(ReaderTheme.System, ReaderFont.Serif, 18, 70), UserSettingsStore.Defaults);
    }

    [Fact]
    public async Task SavedSettings_AreReturnedAfterwards()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");
        await GetAsync(alice); // Caches the defaults first: the save must replace them.

        var saved = await ApiClient.ReadAsync<ReaderSettings>(await alice.PutAsync("/api/settings", Dark));
        var changed = await ApiClient.ReadAsync<ReaderSettings>(
            await alice.PutAsync("/api/settings", Dark with { Theme = ReaderTheme.Sepia, FontSize = 32 }));

        Assert.Equal(new ReaderSettings(ReaderTheme.Dark, ReaderFont.Sans, 20, 60), saved);
        Assert.Equal(new ReaderSettings(ReaderTheme.Sepia, ReaderFont.Sans, 32, 60), changed);
        Assert.Equal(changed, await GetAsync(alice));
    }

    [Fact]
    public async Task Settings_AreReadFromTheDatabaseOnce_UntilTheyAreSaved()
    {
        var queries = new CountSettingsReads();
        await using var api = await LecternApiFactory.StartAsync(
            database, configureServices: services => services.ConfigureDbContext<LecternDbContext>(o => o.AddInterceptors(queries)));
        using var alice = await api.CreateSignedInClientAsync("alice");

        await GetAsync(alice);
        await GetAsync(alice);
        var readsBeforeSaving = queries.Count;
        await ApiClient.ReadAsync<ReaderSettings>(await alice.PutAsync("/api/settings", Dark));
        var readsAfterSaving = queries.Count;
        await GetAsync(alice);
        await GetAsync(alice);

        Assert.Equal(1, readsBeforeSaving);
        Assert.Equal(1, readsAfterSaving);
        Assert.Equal(2, queries.Count);
    }

    [Fact]
    public async Task SavingTheSameSettingsTwice_KeepsOneRow()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        await ApiClient.ReadAsync<ReaderSettings>(await alice.PutAsync("/api/settings", Dark));
        await ApiClient.ReadAsync<ReaderSettings>(await alice.PutAsync("/api/settings", Dark));

        await using var db = MariaDbFixture.CreateContext(api.ConnectionString, userId: null);
        Assert.Equal(1, await db.UserSettings.IgnoreQueryFilters().CountAsync(Ct));
    }

    [Fact]
    public async Task EachUser_HasTheirOwnSettings()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");

        await ApiClient.ReadAsync<ReaderSettings>(await alice.PutAsync("/api/settings", Dark));

        Assert.Equal(UserSettingsStore.Defaults, await GetAsync(bob));
        Assert.Equal(ReaderTheme.Dark, (await GetAsync(alice)).Theme);
    }

    [Fact]
    public async Task LosingARaceToCreateTheRow_StillSavesTheRequestedSettings()
    {
        LecternApiFactory? factory = null;
        var competitor = new CreateTheRowFirst(() => factory!.ConnectionString);
        await using var api = factory = await LecternApiFactory.StartAsync(
            database, configureServices: services => services.ConfigureDbContext<LecternDbContext>(o => o.AddInterceptors(competitor)));
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.PutAsync("/api/settings", Dark);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(competitor.Inserted);
        Assert.Equal(new ReaderSettings(ReaderTheme.Dark, ReaderFont.Sans, 20, 60), await GetAsync(alice));
    }

    [Theory]
    [InlineData("""{"theme":"Dark","fontFamily":"Sans","fontSize":13,"lineWidth":60}""")]
    [InlineData("""{"theme":"Dark","fontFamily":"Sans","fontSize":33,"lineWidth":60}""")]
    [InlineData("""{"theme":"Dark","fontFamily":"Sans","fontSize":20,"lineWidth":44}""")]
    [InlineData("""{"theme":"Dark","fontFamily":"Sans","fontSize":20,"lineWidth":91}""")]
    [InlineData("""{"theme":7,"fontFamily":"Sans","fontSize":20,"lineWidth":60}""")]
    [InlineData("""{"theme":"Purple","fontFamily":"Sans","fontSize":20,"lineWidth":60}""")]
    [InlineData("""{"theme":"Dark","fontFamily":"Comic","fontSize":20,"lineWidth":60}""")]
    [InlineData("""{"theme":"Dark","fontSize":20,"lineWidth":60}""")]
    [InlineData("""{"theme":"Dark","fontFamily":"Sans","lineWidth":60}""")]
    [InlineData("""{"theme":"Dark","fontFamily":"Sans","fontSize":20}""")]
    [InlineData("""{"fontFamily":"Sans","fontSize":20,"lineWidth":60}""")]
    public async Task BadSettings_AreRejected(string json)
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var alice = await api.CreateSignedInClientAsync("alice");

        var response = await alice.PutAsync("/api/settings", JsonDocument.Parse(json).RootElement);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(UserSettingsStore.Defaults, await GetAsync(alice));
    }

    [Fact]
    public async Task SignedOut_Returns401()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var anonymous = api.CreateApiClient();

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/settings")).StatusCode);
    }

    private static async Task<ReaderSettings> GetAsync(ApiClient client) =>
        await ApiClient.ReadAsync<ReaderSettings>(await client.GetAsync("/api/settings"));

    /// <summary>Counts the queries that read settings rows.</summary>
    private sealed class CountSettingsReads : DbCommandInterceptor
    {
        private int _count;

        public int Count => _count;

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.StartsWith("SELECT", StringComparison.Ordinal)
                && command.CommandText.Contains("`UserSettings`", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _count);
            }

            return ValueTask.FromResult(result);
        }
    }

    /// <summary>Just before the endpoint inserts the user's settings row, inserts one with other values from another connection.</summary>
    private sealed class CreateTheRowFirst(Func<string> connectionString) : SaveChangesInterceptor
    {
        public bool Inserted { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            var pending = eventData.Context?.ChangeTracker.Entries<UserSettings>().FirstOrDefault(e => e.State == EntityState.Added)?.Entity;
            if (!Inserted && pending is not null)
            {
                await using var other = MariaDbFixture.CreateContext(connectionString(), pending.UserId);
                other.UserSettings.Add(new UserSettings { UserId = pending.UserId, Theme = ReaderTheme.Light, FontSize = 14 });
                await other.SaveChangesAsync(cancellationToken);
                Inserted = true;
            }

            return result;
        }
    }
}
