using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Fetching;
using Microsoft.EntityFrameworkCore;
using MySqlConnector;

namespace Lectern.Api.Features.Articles;

/// <summary>
/// Saves a link for the current user. A link that's already saved is moved back to the Inbox instead of duplicated,
/// and re-queued if its last fetch failed.
/// </summary>
public sealed class ArticleSaver(LecternDbContext db, ICurrentUser currentUser, TimeProvider clock, FetchQueueSignal fetchQueue)
{
    public async Task<Article> SaveAsync(Uri normalizedUrl, CancellationToken cancellationToken)
    {
        var hash = UrlNormalizer.Hash(normalizedUrl);
        for (var attempt = 0; ; attempt++)
        {
            var now = clock.GetUtcNow();
            var article = await db.Articles.SingleOrDefaultAsync(a => a.UrlHash == hash, cancellationToken);
            if (article is null)
            {
                article = new Article
                {
                    UserId = currentUser.RequireUserId(),
                    Url = normalizedUrl.AbsoluteUri,
                    UrlHash = hash,
                    SavedAt = now,
                    Status = ArticleStatus.Pending,
                    NextAttemptAt = now,
                };
                db.Articles.Add(article);
            }
            else
            {
                article.IsArchived = false;
                article.SavedAt = now;
                if (article.Status == ArticleStatus.Failed)
                {
                    article.Status = ArticleStatus.Pending;
                    article.FetchAttempts = 0;
                    article.FailureReason = null;
                    article.NextAttemptAt = now;
                }
            }

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                if (article.Status == ArticleStatus.Pending)
                {
                    fetchQueue.Notify();
                }

                return article;
            }
            catch (DbUpdateException error) when (attempt == 0 && error.InnerException is MySqlException { ErrorCode: MySqlErrorCode.DuplicateKeyEntry })
            {
                // The same link was saved by a concurrent request; that row exists now, so update it instead.
                db.ChangeTracker.Clear();
            }
        }
    }
}
