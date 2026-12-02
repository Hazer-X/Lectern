using System.Diagnostics;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Fetching;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Lectern.Api.Tests.Articles;

public sealed class ArticleSaverTests(MariaDbFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task LosingARaceWithAnotherSave_UpdatesTheRowThatWon()
    {
        var alice = await TestData.CreateUserAsync(database);
        var url = UrlNormalizer.Normalize("https://example.com/race")!;
        var competitor = new SaveTheSameLinkFirst(database, alice, url);
        var options = new DbContextOptionsBuilder<LecternDbContext>();
        DatabaseSetup.UseMariaDb(options, database.ConnectionString);
        options.AddInterceptors(competitor);
        await using var db = new LecternDbContext(options.Options, new FixedCurrentUser(alice));

        var saved = await new ArticleSaver(db, new FixedCurrentUser(alice), TimeProvider.System, new FetchQueueSignal()).SaveAsync(url, Ct);

        Assert.Equal(competitor.InsertedId, saved.Id);
        await using var check = database.CreateContext(alice);
        Assert.Equal(1, await check.Articles.CountAsync(Ct));
    }

    [Fact]
    public async Task SavingANewLink_WakesTheFetchQueue()
    {
        var alice = await TestData.CreateUserAsync(database);
        var signal = new FetchQueueSignal();
        await using var db = database.CreateContext(alice);

        await new ArticleSaver(db, new FixedCurrentUser(alice), TimeProvider.System, signal)
            .SaveAsync(UrlNormalizer.Normalize($"https://example.com/{Guid.NewGuid():N}")!, Ct);

        Assert.True(await IsSignalledAsync(signal));
    }

    [Fact]
    public async Task SavingAnAlreadyFetchedLink_DoesNotWakeTheFetchQueue()
    {
        var alice = await TestData.CreateUserAsync(database);
        var article = TestData.NewArticle(alice, $"https://example.com/{Guid.NewGuid():N}");
        article.Status = ArticleStatus.Ready;
        await using (var seed = database.CreateContext(alice))
        {
            seed.Articles.Add(article);
            await seed.SaveChangesAsync(Ct);
        }

        var signal = new FetchQueueSignal();
        await using var db = database.CreateContext(alice);

        await new ArticleSaver(db, new FixedCurrentUser(alice), TimeProvider.System, signal).SaveAsync(new Uri(article.Url), Ct);

        Assert.False(await IsSignalledAsync(signal));
    }

    /// <summary>A notified signal returns at once; otherwise the wait runs its full 500 ms.</summary>
    private static async Task<bool> IsSignalledAsync(FetchQueueSignal signal)
    {
        var started = Stopwatch.GetTimestamp();
        await signal.WaitAsync(TimeSpan.FromMilliseconds(500), Ct);
        return Stopwatch.GetElapsedTime(started) < TimeSpan.FromMilliseconds(400);
    }

    /// <summary>Saves the same link from another connection just before the saver writes, forcing the duplicate key.</summary>
    private sealed class SaveTheSameLinkFirst(MariaDbFixture database, Guid userId, Uri url) : SaveChangesInterceptor
    {
        public long? InsertedId { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (InsertedId is null)
            {
                await using var other = database.CreateContext(userId);
                var article = TestData.NewArticle(userId, url.AbsoluteUri);
                other.Articles.Add(article);
                await other.SaveChangesAsync(cancellationToken);
                InsertedId = article.Id;
            }

            return result;
        }
    }
}
