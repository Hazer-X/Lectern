using Lectern.Api.Data;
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
