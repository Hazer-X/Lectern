using System.Globalization;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Fetching;
using Lectern.Api.Features.Tags;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Features.Imports;

/// <summary>
/// Turns a parsed import into Pending articles and tags in bounded batches, updating the <see cref="ImportJob"/>
/// progress after every batch. Uses <see cref="FixedCurrentUser"/> so every query stays inside the user isolation
/// filter.
/// </summary>
public sealed partial class ImportProcessor(
    DbContextOptions<LecternDbContext> dbOptions,
    TimeProvider clock,
    FetchQueueSignal fetchQueue,
    ILogger<ImportProcessor> logger)
{
    /// <summary>Matches MariaDB's utf8mb4 accent- and case-insensitive tag collation.</summary>
    private static readonly StringComparer TagNameComparer =
        StringComparer.Create(CultureInfo.InvariantCulture, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace);

    public async Task ProcessAsync(
        long jobId,
        Guid userId,
        IReadOnlyList<ImportedArticle> items,
        CancellationToken cancellationToken,
        int batchSize = ImportLimits.BatchSize,
        Func<ImportJob, Task>? onBatchCompleted = null)
    {
        await using var db = new LecternDbContext(dbOptions, new FixedCurrentUser(userId));
        var job = await db.ImportJobs.SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        job.Status = ImportStatus.Running;
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            foreach (var chunk in items.Chunk(batchSize))
            {
                cancellationToken.ThrowIfCancellationRequested();
                var (addedPending, updatedJob) = await ProcessBatchWithRetryAsync(db, jobId, userId, chunk, cancellationToken);
                if (updatedJob is null)
                {
                    return;
                }

                if (addedPending)
                {
                    fetchQueue.Notify();
                }

                if (onBatchCompleted is not null)
                {
                    await onBatchCompleted(updatedJob);
                }
            }

            var finished = await db.ImportJobs.SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
            if (finished is not null)
            {
                finished.Status = ImportStatus.Completed;
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            LogImportFailed(error, jobId);
            await MarkFailedAsync(jobId, userId);
        }
    }

    private async Task<(bool AddedPending, ImportJob? Job)> ProcessBatchWithRetryAsync(
        LecternDbContext db, long jobId, Guid userId, ImportedArticle[] batch, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            db.ChangeTracker.Clear();
            try
            {
                return await ProcessBatchAsync(db, jobId, userId, batch, cancellationToken);
            }
            catch (DbUpdateException error) when (attempt == 0 && DbErrors.IsDuplicateKey(error))
            {
                // A concurrent save or import created one of these links or tags; clear and re-apply the batch.
            }
        }
    }

    private async Task<(bool AddedPending, ImportJob? Job)> ProcessBatchAsync(
        LecternDbContext db, long jobId, Guid userId, ImportedArticle[] batch, CancellationToken cancellationToken)
    {
        var job = await db.ImportJobs.SingleOrDefaultAsync(j => j.Id == jobId, cancellationToken);
        if (job is null)
        {
            return (false, null);
        }

        var (normalized, batchFailed) = NormalizeBatch(batch);
        var tagsByName = await EnsureTagsAsync(db, userId, normalized, cancellationToken);
        var addedPending = await UpsertArticlesAsync(db, jobId, userId, normalized, tagsByName, cancellationToken);

        job.Processed += batch.Length;
        job.Failed += batchFailed;
        await db.SaveChangesAsync(cancellationToken);
        return (addedPending, job);
    }

    private static (List<NormalizedItem> Items, int Failed) NormalizeBatch(ImportedArticle[] batch)
    {
        var byHash = new Dictionary<string, NormalizedItem>(StringComparer.Ordinal);
        var ordered = new List<NormalizedItem>(batch.Length);
        var failed = 0;

        foreach (var item in batch)
        {
            if (UrlNormalizer.Normalize(item.Url) is not { } url)
            {
                failed++;
                continue;
            }

            var hash = UrlNormalizer.Hash(url);
            var key = Convert.ToHexString(hash);
            var cleanedTags = CleanTags(item.Tags);

            if (byHash.TryGetValue(key, out var existing))
            {
                foreach (var tag in cleanedTags)
                {
                    existing.Tags.Add(tag);
                }

                continue;
            }

            var normalized = new NormalizedItem(url, hash, key, item, cleanedTags);
            byHash[key] = normalized;
            ordered.Add(normalized);
        }

        return (ordered, failed);
    }

    private static async Task<Dictionary<string, Tag>> EnsureTagsAsync(
        LecternDbContext db, Guid userId, List<NormalizedItem> items, CancellationToken cancellationToken)
    {
        var needed = new HashSet<string>(TagNameComparer);
        foreach (var item in items)
        {
            needed.UnionWith(item.Tags);
        }

        if (needed.Count == 0)
        {
            return new Dictionary<string, Tag>(TagNameComparer);
        }

        var existing = await db.Tags.ToListAsync(cancellationToken);
        var byName = new Dictionary<string, Tag>(TagNameComparer);
        foreach (var tag in existing)
        {
            byName.TryAdd(tag.Name, tag);
        }

        var created = false;
        foreach (var name in needed)
        {
            if (!byName.ContainsKey(name))
            {
                var tag = new Tag { UserId = userId, Name = name };
                db.Tags.Add(tag);
                byName[name] = tag;
                created = true;
            }
        }

        if (created)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return byName;
    }

    private async Task<bool> UpsertArticlesAsync(
        LecternDbContext db,
        long jobId,
        Guid userId,
        List<NormalizedItem> items,
        Dictionary<string, Tag> tagsByName,
        CancellationToken cancellationToken)
    {
        if (items.Count == 0)
        {
            return false;
        }

        var hashes = items.Select(i => i.Hash).ToList();
        var existingRows = await db.Articles
            .Include(a => a.ArticleTags)
            .Where(a => hashes.Contains(a.UrlHash))
            .ToListAsync(cancellationToken);
        var existingByKey = existingRows.ToDictionary(a => Convert.ToHexString(a.UrlHash), StringComparer.Ordinal);

        var now = clock.GetUtcNow();
        var addedPending = false;
        foreach (var item in items)
        {
            if (existingByKey.TryGetValue(item.HashKey, out var existing))
            {
                AttachTags(existing, userId, item.Tags, tagsByName);
                continue;
            }

            var article = new Article
            {
                UserId = userId,
                Url = item.Url.AbsoluteUri,
                UrlHash = item.Hash,
                Title = item.Source.Title is { } title ? ArticleLimits.Truncate(title, ArticleLimits.Title) : null,
                SavedAt = item.Source.SavedAt ?? now,
                IsArchived = item.Source.IsArchived,
                IsFavorite = item.Source.IsFavorite,
                Status = ArticleStatus.Pending,
                NextAttemptAt = now,
                ImportJobId = jobId,
            };
            AttachTags(article, userId, item.Tags, tagsByName);
            db.Articles.Add(article);
            addedPending = true;
        }

        return addedPending;
    }

    private static void AttachTags(Article article, Guid userId, HashSet<string> tagNames, Dictionary<string, Tag> tagsByName)
    {
        if (tagNames.Count == 0)
        {
            return;
        }

        var present = article.ArticleTags.Select(t => t.TagId).ToHashSet();
        foreach (var name in tagNames)
        {
            if (present.Count >= TagEndpoints.MaxTagsPerArticle)
            {
                break;
            }

            if (tagsByName.TryGetValue(name, out var tag) && present.Add(tag.Id))
            {
                article.ArticleTags.Add(new ArticleTag { UserId = userId, ArticleId = article.Id, TagId = tag.Id });
            }
        }
    }

    private static HashSet<string> CleanTags(IReadOnlyList<string> rawTags)
    {
        var cleaned = new HashSet<string>(TagNameComparer);
        foreach (var raw in rawTags)
        {
            if (Tag.CleanName(raw) is { } name)
            {
                cleaned.Add(name);
            }
        }

        return cleaned;
    }

    private async Task MarkFailedAsync(long jobId, Guid userId)
    {
        try
        {
            await using var db = new LecternDbContext(dbOptions, new FixedCurrentUser(userId));
            await db.ImportJobs
                .Where(j => j.Id == jobId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(j => j.Status, ImportStatus.Failed));
        }
        catch (Exception error)
        {
            LogMarkFailedError(error, jobId);
        }
    }

    private sealed record NormalizedItem(Uri Url, byte[] Hash, string HashKey, ImportedArticle Source, HashSet<string> Tags);

    [LoggerMessage(Level = LogLevel.Error, Message = "Import job {ImportJobId} failed.")]
    private partial void LogImportFailed(Exception error, long importJobId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Could not mark import job {ImportJobId} as failed.")]
    private partial void LogMarkFailedError(Exception error, long importJobId);
}
