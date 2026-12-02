using Serilog;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Lectern.Api;

/// <summary>Structured JSON logging (Serilog) and opt-in error reporting (Sentry, enabled only when Sentry:Dsn is set).</summary>
public static class ObservabilitySetup
{
    public static WebApplicationBuilder AddLecternObservability(this WebApplicationBuilder builder)
    {
        builder.Services.AddSerilog((_, logger) => logger
            .MinimumLevel.Information()
            .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
            .MinimumLevel.Override("Microsoft.EntityFrameworkCore.Database.Command", LogEventLevel.Warning)
            .MinimumLevel.Override("System.Net.Http.HttpClient", LogEventLevel.Warning)
            .ReadFrom.Configuration(builder.Configuration)
            .Enrich.FromLogContext()
            .WriteTo.Console(new RenderedCompactJsonFormatter()));

        var sentryDsn = builder.Configuration["Sentry:Dsn"];
        if (!string.IsNullOrWhiteSpace(sentryDsn))
        {
            builder.WebHost.UseSentry(options =>
            {
                options.Dsn = sentryDsn;
                options.SendDefaultPii = false;
                options.ServerName = string.Empty;
            });
        }

        return builder;
    }
}
