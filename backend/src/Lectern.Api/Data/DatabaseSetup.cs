using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Data;

/// <summary>Database startup settings ("Database" section).</summary>
public sealed class DatabaseOptions
{
    public const string Section = "Database";

    /// <summary>Apply pending EF Core migrations during startup (opt-in; off by default).</summary>
    public bool MigrateOnStartup { get; set; }
}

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

    public static async Task ApplyStartupMigrationsAsync(this WebApplication app)
    {
        var options = app.Configuration.GetSection(DatabaseOptions.Section).Get<DatabaseOptions>();
        if (options?.MigrateOnStartup != true)
        {
            return;
        }

        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LecternDbContext>();
        await db.Database.MigrateAsync();
    }
}
