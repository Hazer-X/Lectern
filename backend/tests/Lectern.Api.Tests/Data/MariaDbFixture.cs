using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;
using Testcontainers.MariaDb;

[assembly: AssemblyFixture(typeof(MariaDbFixture))]

namespace Lectern.Api.Tests.Data;

/// <summary>
/// One real MariaDB (in Docker) for the whole test run. Data tests share its migrated default database and stay
/// independent by creating fresh users; API tests that need an empty database get their own.
/// </summary>
public sealed class MariaDbFixture : IAsyncLifetime
{
    // Root, so tests can create a database each. The token size matches the compose files: FULLTEXT skips words
    // shorter than 3 characters by default, so searches for "AI" or "Go" would find nothing.
    private readonly MariaDbContainer _container = new MariaDbBuilder("mariadb:11.8")
        .WithUsername("root")
        .WithCommand("--innodb-ft-min-token-size=2")
        .Build();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = CreateContext(userId: null);
        await db.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    /// <summary>The shared, migrated database.</summary>
    public string ConnectionString => _container.GetConnectionString();

    /// <summary>A context on the shared database that acts as <paramref name="userId"/>; null acts as nobody.</summary>
    public LecternDbContext CreateContext(Guid? userId) => CreateContext(ConnectionString, userId);

    /// <summary>Creates a new, empty, migrated database and returns its connection string.</summary>
    public async Task<string> CreateMigratedDatabaseAsync()
    {
        var connectionString = CreateDatabaseConnectionString();
        await using var db = CreateContext(connectionString, userId: null);
        await db.Database.MigrateAsync(TestContext.Current.CancellationToken);
        return connectionString;
    }

    /// <summary>Connection string for a new database name that has not been created or migrated yet.</summary>
    public string CreateDatabaseConnectionString() =>
        new MySqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = $"t{Guid.NewGuid():N}",
        }.ConnectionString;

    public static LecternDbContext CreateContext(string connectionString, Guid? userId)
    {
        var options = new DbContextOptionsBuilder<LecternDbContext>();
        DatabaseSetup.UseMariaDb(options, connectionString);
        return new LecternDbContext(options.Options, new FixedCurrentUser(userId));
    }
}
