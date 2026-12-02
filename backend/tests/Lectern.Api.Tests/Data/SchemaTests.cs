using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Tests.Data;

public sealed class SchemaTests(MariaDbFixture database)
{
    [Fact]
    public async Task Migrations_ApplyCleanlyToAnEmptyDatabase()
    {
        await using var db = database.CreateContext(userId: null);

        Assert.Empty(await db.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken));
        Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Model_HasNoChangesMissingFromMigrations()
    {
        await using var db = database.CreateContext(userId: null);

        Assert.False(db.Database.HasPendingModelChanges(), "Run 'dotnet ef migrations add <Name>' for the model changes.");
    }

    [Fact]
    public async Task ArticleContent_StoresLongSearchText()
    {
        var userId = await TestData.CreateUserAsync(database);
        await using var db = database.CreateContext(userId);
        var article = TestData.NewArticle(userId, "https://example.com/long");
        db.Articles.Add(article);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var searchText = new string('a', 100_000);
        db.ArticleContents.Add(new ArticleContent { UserId = userId, ArticleId = article.Id, Html = "<p>a</p>", SearchText = searchText });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        await using var reader = database.CreateContext(userId);
        var stored = await reader.ArticleContents.Where(c => c.ArticleId == article.Id).Select(c => c.SearchText).SingleAsync(TestContext.Current.CancellationToken);
        Assert.Equal(searchText.Length, stored.Length);
    }

    [Fact]
    public async Task EveryEntityWithAUserId_IsUserOwnedAndFiltered()
    {
        await using var db = database.CreateContext(userId: null);

        var lecternEntities = db.Model.GetEntityTypes().Where(t => t.ClrType.Namespace!.StartsWith("Lectern.", StringComparison.Ordinal));
        foreach (var entity in lecternEntities.Where(t => t.FindProperty(nameof(IUserOwned.UserId)) is not null))
        {
            Assert.True(typeof(IUserOwned).IsAssignableFrom(entity.ClrType), $"{entity.ClrType.Name} has a UserId but isn't IUserOwned.");
            Assert.Contains(entity.GetDeclaredQueryFilters(), f => f.Key == LecternDbContext.UserIsolationFilter);
        }
    }
}
