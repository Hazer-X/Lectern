using Lectern.Api.Data;
using Lectern.Api.Features.Tags;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Tests.Data;

public sealed class UserIsolationTests(MariaDbFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owner_SeesExactlyTheirOwnRows()
    {
        var alice = await TestData.CreateUserAsync(database);
        await TestData.SeedOneOfEachAsync(database, alice);

        await using var db = database.CreateContext(alice);

        Assert.All(await CountEveryUserOwnedSetAsync(db), count => Assert.Equal(1, count.Value));
    }

    [Fact]
    public async Task OtherUser_SeesNoneOfTheOwnersRows()
    {
        var alice = await TestData.CreateUserAsync(database);
        var bob = await TestData.CreateUserAsync(database);
        await TestData.SeedOneOfEachAsync(database, alice);

        await using var db = database.CreateContext(bob);

        Assert.All(await CountEveryUserOwnedSetAsync(db), count => Assert.Equal(0, count.Value));
    }

    [Fact]
    public async Task NoUser_SeesNothing()
    {
        var alice = await TestData.CreateUserAsync(database);
        await TestData.SeedOneOfEachAsync(database, alice);

        await using var db = database.CreateContext(userId: null);

        Assert.All(await CountEveryUserOwnedSetAsync(db), count => Assert.Equal(0, count.Value));
    }

    [Fact]
    public async Task Database_RefusesToTagAnArticleWithAnotherUsersTag()
    {
        var alice = await TestData.CreateUserAsync(database);
        var bob = await TestData.CreateUserAsync(database);
        await using var db = database.CreateContext(alice);
        var article = TestData.NewArticle(alice, "https://example.com/a");
        var bobsTag = new Tag { UserId = bob, Name = "bob-only" };
        db.AddRange(article, bobsTag);
        await db.SaveChangesAsync(Ct);

        db.ArticleTags.Add(new ArticleTag { UserId = alice, ArticleId = article.Id, TagId = bobsTag.Id });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    /// <summary>Row counts of every user-owned table as seen through the query filters, keyed by table.</summary>
    private static async Task<Dictionary<string, int>> CountEveryUserOwnedSetAsync(LecternDbContext db) => new()
    {
        [nameof(db.Articles)] = await db.Articles.CountAsync(Ct),
        [nameof(db.ArticleContents)] = await db.ArticleContents.CountAsync(Ct),
        [nameof(db.Tags)] = await db.Tags.CountAsync(Ct),
        [nameof(db.ArticleTags)] = await db.ArticleTags.CountAsync(Ct),
        [nameof(db.Highlights)] = await db.Highlights.CountAsync(Ct),
        [nameof(db.ApiTokens)] = await db.ApiTokens.CountAsync(Ct),
        [nameof(db.ImportJobs)] = await db.ImportJobs.CountAsync(Ct),
        [nameof(db.UserSettings)] = await db.UserSettings.CountAsync(Ct),
    };
}
