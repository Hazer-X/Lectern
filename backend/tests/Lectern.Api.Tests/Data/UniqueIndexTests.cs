using System.Security.Cryptography;
using Lectern.Api.Features.Tags;
using Lectern.Api.Features.Tokens;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Tests.Data;

public sealed class UniqueIndexTests(MariaDbFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SameUrlTwiceForOneUser_IsRejected()
    {
        var alice = await TestData.CreateUserAsync(database);
        await using var db = database.CreateContext(alice);
        db.Articles.Add(TestData.NewArticle(alice, "https://example.com/same"));
        await db.SaveChangesAsync(Ct);

        db.Articles.Add(TestData.NewArticle(alice, "https://example.com/same"));

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task SameUrlForTwoUsers_IsAllowed()
    {
        var alice = await TestData.CreateUserAsync(database);
        var bob = await TestData.CreateUserAsync(database);
        await using var db = database.CreateContext(alice);

        db.Articles.AddRange(TestData.NewArticle(alice, "https://example.com/shared"), TestData.NewArticle(bob, "https://example.com/shared"));

        Assert.Equal(2, await db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task SameTagNameTwiceForOneUser_IsRejected()
    {
        var alice = await TestData.CreateUserAsync(database);
        await using var db = database.CreateContext(alice);
        db.Tags.Add(new Tag { UserId = alice, Name = "news" });
        await db.SaveChangesAsync(Ct);

        db.Tags.Add(new Tag { UserId = alice, Name = "news" });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task SameTokenHashTwice_IsRejectedEvenAcrossUsers()
    {
        var alice = await TestData.CreateUserAsync(database);
        var bob = await TestData.CreateUserAsync(database);
        var hash = RandomNumberGenerator.GetBytes(32);
        await using var db = database.CreateContext(alice);
        db.ApiTokens.Add(new ApiToken { UserId = alice, Name = "a", TokenHash = hash, CreatedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync(Ct);

        db.ApiTokens.Add(new ApiToken { UserId = bob, Name = "b", TokenHash = hash, CreatedAt = DateTimeOffset.UtcNow });

        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
    }
}
