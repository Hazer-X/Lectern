using System.Diagnostics;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static Lectern.Api.ApiResults;

namespace Lectern.Api.Features.Imports;

public static class ImportEndpoints
{
    private const int RecentJobsLimit = 20;

    /// <summary>Room above the 10 MB file cap for multipart boundaries and form fields.</summary>
    private const long MaxMultipartBytes = ImportLimits.MaxUploadBytes + (64 * 1024);

    public sealed record ImportJobResponse(
        long Id,
        ImportSource Source,
        ImportStatus Status,
        int Total,
        int Processed,
        int Failed,
        int ArticlesReady,
        int ArticlesPending,
        int ArticlesFailed,
        DateTimeOffset CreatedAt);

    public static void MapImportEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/imports");
        group.MapGet("/", ListAsync);
        group.MapGet("/{id:long}", GetAsync);
        group.MapPost("/", StartAsync)
            .Accepts<IFormFile>("multipart/form-data")
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge);
    }

    private static async Task<List<ImportJobResponse>> ListAsync(LecternDbContext db, CancellationToken cancellationToken)
    {
        var jobs = await db.ImportJobs
            .OrderByDescending(j => j.CreatedAt)
            .ThenByDescending(j => j.Id)
            .Take(RecentJobsLimit)
            .ToListAsync(cancellationToken);
        return await WithArticleCountsAsync(db, jobs, cancellationToken);
    }

    private static async Task<Results<Ok<ImportJobResponse>, NotFound>> GetAsync(
        long id, LecternDbContext db, CancellationToken cancellationToken)
    {
        var job = await db.ImportJobs.SingleOrDefaultAsync(j => j.Id == id, cancellationToken);
        if (job is null)
        {
            return TypedResults.NotFound();
        }

        var responses = await WithArticleCountsAsync(db, [job], cancellationToken);
        return TypedResults.Ok(responses[0]);
    }

    /// <summary>
    /// Validates and parses the uploaded file synchronously (so format errors answer 400 immediately), then queues
    /// batched insertion and returns 202 with the new job.
    /// </summary>
    private static async Task<Results<Accepted<ImportJobResponse>, ValidationProblem, ProblemHttpResult>> StartAsync(
        HttpContext httpContext,
        IEnumerable<IImportParser> parsers,
        LecternDbContext db,
        ICurrentUser currentUser,
        TimeProvider clock,
        ImportWorkChannel channel,
        CancellationToken cancellationToken)
    {
        var request = httpContext.Request;
        if (!request.HasFormContentType)
        {
            return Invalid("file", "Upload the export file as multipart/form-data.");
        }

        if (request.ContentLength > MaxMultipartBytes)
        {
            return TooLarge();
        }

        if (httpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } sizeFeature)
        {
            sizeFeature.MaxRequestBodySize = MaxMultipartBytes;
        }

        IFormCollection form;
        try
        {
            form = await request.ReadFormAsync(
                new FormOptions { MultipartBodyLengthLimit = MaxMultipartBytes, ValueLengthLimit = 1024 },
                cancellationToken);
        }
        catch (InvalidDataException)
        {
            return TooLarge();
        }
        catch (BadHttpRequestException error) when (error.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return TooLarge();
        }

        var sourceText = form["source"].ToString();
        if (!Enum.TryParse<ImportSource>(sourceText, ignoreCase: true, out var source) || !Enum.IsDefined(source))
        {
            return Invalid("source", "Choose Pocket, Instapaper, Omnivore, UrlList or Lectern.");
        }

        var file = form.Files.GetFile("file") ?? (form.Files.Count > 0 ? form.Files[0] : null);
        if (file is null || file.Length == 0)
        {
            return Invalid("file", "Choose an export file to import.");
        }

        if (file.Length > ImportLimits.MaxUploadBytes)
        {
            return TooLarge();
        }

        var parser = parsers.Single(p => p.Source == source);
        ImportParseResult parsed;
        await using (var stream = file.OpenReadStream())
        {
            parsed = parser.Parse(stream);
        }

        if (parsed.Error is not null)
        {
            return Invalid("file", parsed.Error);
        }

        var items = parsed.Items ?? throw new UnreachableException();
        if (items.Count == 0)
        {
            return Invalid("file", "No links were found in this file.");
        }

        if (items.Count > ImportLimits.MaxItemsPerImport)
        {
            return Invalid("file", $"An import can contain at most {ImportLimits.MaxItemsPerImport} links.");
        }

        var userId = currentUser.RequireUserId();
        var job = new ImportJob
        {
            UserId = userId,
            Source = source,
            Status = ImportStatus.Pending,
            Total = items.Count,
            CreatedAt = clock.GetUtcNow(),
        };
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync(cancellationToken);

        await channel.EnqueueAsync(new ImportWorkItem(job.Id, userId, items), cancellationToken);

        var created = new ImportJobResponse(
            job.Id, job.Source, job.Status, job.Total, job.Processed, job.Failed,
            ArticlesReady: 0, ArticlesPending: 0, ArticlesFailed: 0, job.CreatedAt);
        return TypedResults.Accepted($"/api/imports/{job.Id}", created);
    }

    private static async Task<List<ImportJobResponse>> WithArticleCountsAsync(
        LecternDbContext db, List<ImportJob> jobs, CancellationToken cancellationToken)
    {
        if (jobs.Count == 0)
        {
            return [];
        }

        var ids = jobs.Select(j => j.Id).ToList();
        var counts = await db.Articles
            .Where(a => a.ImportJobId != null && ids.Contains(a.ImportJobId.Value))
            .GroupBy(a => new { JobId = a.ImportJobId!.Value, a.Status })
            .Select(g => new { g.Key.JobId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var byJob = counts.GroupBy(c => c.JobId).ToDictionary(g => g.Key, g => g.ToList());
        return jobs.Select(job =>
        {
            var ready = 0;
            var pending = 0;
            var failed = 0;
            if (byJob.TryGetValue(job.Id, out var rows))
            {
                foreach (var row in rows)
                {
                    switch (row.Status)
                    {
                        case ArticleStatus.Ready:
                            ready += row.Count;
                            break;
                        case ArticleStatus.Pending or ArticleStatus.Fetching:
                            pending += row.Count;
                            break;
                        case ArticleStatus.Failed:
                            failed += row.Count;
                            break;
                    }
                }
            }

            return new ImportJobResponse(
                job.Id, job.Source, job.Status, job.Total, job.Processed, job.Failed,
                ready, pending, failed, job.CreatedAt);
        }).ToList();
    }

    private static ProblemHttpResult TooLarge() =>
        TypedResults.Problem(
            title: $"Import files can be at most {ImportLimits.MaxUploadBytes / (1024 * 1024)} MB.",
            statusCode: StatusCodes.Status413PayloadTooLarge);
}
