using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Testcontainers.MariaDb;

[assembly: AssemblyFixture(typeof(MariaDbFixture))]

namespace Lectern.Api.Tests.Data;

/// <summary>
/// One real MariaDB (in Docker) for the whole test run, migrated once. Tests stay independent by creating fresh users
/// instead of cleaning tables.
/// </summary>
public sealed class MariaDbFixture : IAsyncLifetime
{
    private readonly MariaDbContainer _container = new MariaDbBuilder("mariadb:11.8").Build();

    public async ValueTask InitializeAsync()
    {
        await _container.StartAsync();
        await using var db = CreateContext(userId: null);
        await db.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    /// <summary>A context that acts as <paramref name="userId"/>; null acts as nobody.</summary>
    public LecternDbContext CreateContext(Guid? userId)
    {
        var options = new DbContextOptionsBuilder<LecternDbContext>();
        DatabaseSetup.UseMariaDb(options, _container.GetConnectionString());
        return new LecternDbContext(options.Options, new FixedCurrentUser(userId));
    }
}
