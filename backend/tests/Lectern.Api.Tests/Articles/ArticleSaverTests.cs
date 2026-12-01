using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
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

        var saved = await new ArticleSaver(db, new FixedCurrentUser(alice), TimeProvider.System).SaveAsync(url, Ct);

        Assert.Equal(competitor.InsertedId, saved.Id);
        await using var check = database.CreateContext(alice);
        Assert.Equal(1, await check.Articles.CountAsync(Ct));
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
