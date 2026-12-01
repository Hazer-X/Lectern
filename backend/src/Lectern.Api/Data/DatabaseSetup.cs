using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Data;

public static class DatabaseSetup
{
    public const string ConnectionStringName = "Lectern";

    /// <summary>Fixed rather than auto-detected, so startup and migrations never need a live database connection.</summary>
    private static readonly MariaDbServerVersion ServerVersion = new(new Version(11, 8));

    public static IServiceCollection AddLecternDatabase(this IServiceCollection services) =>
        services.AddDbContext<LecternDbContext>((provider, options) =>
            UseMariaDb(options, provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionStringName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionStringName}' is not configured.")));

    /// <summary>The one place the database provider is configured; tests use it too.</summary>
    public static void UseMariaDb(DbContextOptionsBuilder options, string connectionString) =>
        options.UseMySql(connectionString, ServerVersion);
}
