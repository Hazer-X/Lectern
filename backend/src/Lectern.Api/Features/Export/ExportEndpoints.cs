using System.Diagnostics;
using Lectern.Api.Data;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using static Lectern.Api.ApiResults;

namespace Lectern.Api.Features.Export;

public enum ExportFormat
{
    Json,
    Csv,
    Markdown,
}

public static class ExportEndpoints
{
    public static void MapExportEndpoints(this IEndpointRouteBuilder app) =>
        app.MapGet("/api/export", ExportAsync);

    private static Results<PushStreamHttpResult, ValidationProblem> ExportAsync(
        HttpContext httpContext,
        LecternDbContext db,
        TimeProvider clock,
        CancellationToken cancellationToken,
        string? format = null)
    {
        if (!Enum.TryParse<ExportFormat>(format, ignoreCase: true, out var parsed) || !Enum.IsDefined(parsed))
        {
            return Invalid("format", "Choose json, csv or markdown.");
        }

        // Private user data must not sit in shared caches or browser disk cache.
        httpContext.Response.Headers.CacheControl = "no-store";

        return parsed switch
        {
            ExportFormat.Json => TypedResults.Stream(
                stream => ExportWriter.WriteJsonAsync(stream, db, clock, cancellationToken),
                contentType: "application/json; charset=utf-8",
                fileDownloadName: "lectern-export.json"),
            ExportFormat.Csv => TypedResults.Stream(
                stream => ExportWriter.WriteCsvAsync(stream, db, cancellationToken),
                contentType: "text/csv; charset=utf-8",
                fileDownloadName: "lectern-export.csv"),
            ExportFormat.Markdown => StreamMarkdownZip(httpContext, db, cancellationToken),
            _ => throw new UnreachableException(),
        };
    }

    private static PushStreamHttpResult StreamMarkdownZip(HttpContext httpContext, LecternDbContext db, CancellationToken cancellationToken)
    {
        // ZipArchiveEntry's internal WrappedStream doesn't override DisposeAsync, so closing an entry flushes synchronously.
        if (httpContext.Features.Get<IHttpBodyControlFeature>() is { } bodyControl)
        {
            bodyControl.AllowSynchronousIO = true;
        }

        return TypedResults.Stream(
            stream => ExportWriter.WriteMarkdownZipAsync(stream, db, cancellationToken),
            contentType: "application/zip",
            fileDownloadName: "lectern-export.zip");
    }
}
