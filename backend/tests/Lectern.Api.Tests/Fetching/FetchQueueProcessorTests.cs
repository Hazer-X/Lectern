using Grpc.Core;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Fetching;
using Lectern.Api.Tests.Data;
using Lectern.Contracts.Fetcher;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lectern.Api.Tests.Fetching;

/// <summary>Each test gets its own database: the queue claims due rows of every user, so a shared one would mix tests.</summary>
public sealed class FetchQueueProcessorTests(MariaDbFixture database) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly ManualClock _clock = new(Start);
    private readonly List<LecternDbContext> _contexts = [];
    private string _connectionString = "";
    private Guid _alice;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await database.CreateMigratedDatabaseAsync();
        _alice = await AddUserAsync();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var context in _contexts)
        {
            await context.DisposeAsync();
        }
    }

    [Fact]
    public async Task Claim_TakesDueArticlesOfEveryUser_AndLeasesThem()
    {
        var bob = await AddUserAsync();
        var alicesArticle = await AddArticleAsync(_alice);
        var bobsArticle = await AddArticleAsync(bob);
        await AddArticleAsync(_alice, nextAttemptAt: Start.AddMinutes(1));
        await AddArticleAsync(_alice, status: ArticleStatus.Ready);

        var claims = await Processor().ClaimAsync(10, Ct);

        Assert.Equal([alicesArticle, bobsArticle], claims.Select(c => c.ArticleId).Order());
        Assert.All(claims, claim => Assert.Equal(1, claim.Attempt));
        var article = await LoadAsync(alicesArticle);
        Assert.Equal(ArticleStatus.Fetching, article.Status);
        Assert.Equal(Start + FetchQueueProcessor.Lease, article.NextAttemptAt);
    }

    [Fact]
    public async Task Claim_TakesAtMostTheRequestedNumber_OldestDueFirst()
    {
        var older = await AddArticleAsync(_alice, nextAttemptAt: Start.AddMinutes(-2));
        await AddArticleAsync(_alice, nextAttemptAt: Start.AddMinutes(-1));

        var claims = await Processor().ClaimAsync(1, Ct);

        Assert.Equal(older, Assert.Single(claims).ArticleId);
    }

    [Fact]
    public async Task Claim_DoesNotTakeAnArticleAnotherWorkerHolds()
    {
        await AddArticleAsync(_alice);
        Assert.Single(await Processor().ClaimAsync(10, Ct));

        Assert.Empty(await Processor().ClaimAsync(10, Ct));
    }

    [Fact]
    public async Task Claim_SkipsRowsLockedByAnotherTransaction_InsteadOfWaiting()
    {
        var locked = await AddArticleAsync(_alice);
        var free = await AddArticleAsync(_alice);
        await using var otherWorker = MariaDbFixture.CreateContext(_connectionString, userId: null);
        await using var transaction = await otherWorker.Database.BeginTransactionAsync(Ct);
        await otherWorker.Database.ExecuteSqlAsync($"SELECT Id FROM Articles WHERE Id = {locked} FOR UPDATE", Ct);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));

        var claims = await Processor().ClaimAsync(10, timeout.Token);

        Assert.Equal(free, Assert.Single(claims).ArticleId);
    }

    [Fact]
    public async Task Claim_RetakesAnArticleWhoseLeaseRanOut_AndIgnoresTheLateFirstResult()
    {
        var id = await AddArticleAsync(_alice);
        var first = Assert.Single(await Processor().ClaimAsync(10, Ct));
        _clock.Advance(FetchQueueProcessor.Lease + TimeSpan.FromSeconds(1));

        var second = Assert.Single(await Processor().ClaimAsync(10, Ct));
        await Processor(FakeFetcher.Answering(FakeFetcher.Article("Late"))).FetchAsync(first, Ct);

        Assert.Equal(id, second.ArticleId);
        Assert.Equal(2, second.Attempt);
        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Fetching, article.Status);
        Assert.Null(article.Title);
    }

    [Fact]
    public async Task Claim_FailsAnArticleWhoseLastAttemptNeverFinished()
    {
        var id = await AddArticleAsync(
            _alice, status: ArticleStatus.Fetching, nextAttemptAt: Start.AddSeconds(-1), attempts: FetchQueueProcessor.MaxAttempts);

        Assert.Empty(await Processor().ClaimAsync(10, Ct));

        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Failed, article.Status);
        Assert.NotNull(article.FailureReason);
        Assert.Null(article.NextAttemptAt);
    }

    [Fact]
    public async Task Fetch_Success_StoresTheArticleAndItsContent()
    {
        var id = await AddArticleAsync(_alice);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));
        var fetcher = FakeFetcher.Answering(FakeFetcher.Article());

        await Processor(fetcher).FetchAsync(claim, Ct);

        Assert.Equal([claim.Url], fetcher.RequestedUrls);
        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Ready, article.Status);
        Assert.Null(article.NextAttemptAt);
        Assert.Null(article.FailureReason);
        Assert.Equal("A title", article.Title);
        Assert.Equal("Example", article.SiteName);
        Assert.Equal("https://example.com/final", article.CanonicalUrl);
        Assert.Equal(3, article.WordCount);
        Assert.Null(article.Byline);
        Assert.NotNull(article.Content);
        Assert.Equal(_alice, article.Content.UserId);
        Assert.Equal("<p>Body words here</p>", article.Content.Html);
        Assert.Equal("A title\nBody words here", article.Content.SearchText);
    }

    [Fact]
    public async Task Fetch_CutsOverlongTextAndDropsOverlongUrls()
    {
        var id = await AddArticleAsync(_alice);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));
        var response = FakeFetcher.Article(title: new string('t', ArticleLimits.Title + 10));
        response.Article.LeadImageUrl = "https://example.com/" + new string('i', ArticleLimits.Url);

        await Processor(FakeFetcher.Answering(response)).FetchAsync(claim, Ct);

        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Ready, article.Status);
        Assert.Equal(ArticleLimits.Title, article.Title?.Length);
        Assert.Null(article.LeadImageUrl);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task Fetch_TransientError_SchedulesARetryWithAGrowingDelay(int attempt)
    {
        var id = await AddArticleAsync(_alice, attempts: attempt - 1);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));

        await Processor(FakeFetcher.Answering(FakeFetcher.Error(transient: true))).FetchAsync(claim, Ct);

        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Pending, article.Status);
        Assert.Equal(attempt, article.FetchAttempts);
        Assert.Equal(Start + FetchQueueProcessor.RetryDelays[attempt - 1], article.NextAttemptAt);
        Assert.Equal("The site did not answer.", article.FailureReason);
    }

    [Fact]
    public async Task Fetch_TransientErrorOnTheLastAttempt_FailsTheArticle()
    {
        var id = await AddArticleAsync(_alice, attempts: FetchQueueProcessor.MaxAttempts - 1);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));

        await Processor(FakeFetcher.Answering(FakeFetcher.Error(transient: true))).FetchAsync(claim, Ct);

        Assert.Equal(ArticleStatus.Failed, (await LoadAsync(id)).Status);
    }

    [Fact]
    public async Task Fetch_PermanentError_FailsAtOnce_WithAReasonThatFits()
    {
        var id = await AddArticleAsync(_alice);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));
        var message = new string('m', ArticleLimits.FailureReason + 100);

        await Processor(FakeFetcher.Answering(FakeFetcher.Error(transient: false, message))).FetchAsync(claim, Ct);

        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Failed, article.Status);
        Assert.Null(article.NextAttemptAt);
        Assert.Equal(message[..ArticleLimits.FailureReason], article.FailureReason);
    }

    [Fact]
    public async Task Fetch_WhenTheFetcherIsDown_WaitsWithoutUsingAnAttempt()
    {
        var id = await AddArticleAsync(_alice);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));

        await Processor(FakeFetcher.Failing(StatusCode.Unavailable)).FetchAsync(claim, Ct);

        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Pending, article.Status);
        Assert.Equal(0, article.FetchAttempts);
        Assert.Equal(Start + FetchQueueProcessor.FetcherDownDelay, article.NextAttemptAt);
    }

    [Theory]
    [InlineData(StatusCode.DeadlineExceeded, "The page took too long to fetch.")]
    [InlineData(StatusCode.Internal, "The Fetcher could not process this page.")]
    public async Task Fetch_WhenTheCallFails_CountsAsATransientError(StatusCode code, string reason)
    {
        var id = await AddArticleAsync(_alice);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));

        await Processor(FakeFetcher.Failing(code)).FetchAsync(claim, Ct);

        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Pending, article.Status);
        Assert.Equal(1, article.FetchAttempts);
        Assert.Equal(Start + FetchQueueProcessor.RetryDelays[0], article.NextAttemptAt);
        Assert.Equal(reason, article.FailureReason);
    }

    [Fact]
    public async Task Fetch_EmptyAnswer_FailsTheArticle()
    {
        var id = await AddArticleAsync(_alice);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));

        await Processor(FakeFetcher.Answering(new FetchResponse())).FetchAsync(claim, Ct);

        var article = await LoadAsync(id);
        Assert.Equal(ArticleStatus.Failed, article.Status);
        Assert.Equal("The Fetcher sent an empty answer.", article.FailureReason);
    }

    [Fact]
    public async Task Fetch_OfAnArticleDeletedMeanwhile_DoesNothing()
    {
        var id = await AddArticleAsync(_alice);
        var claim = Assert.Single(await Processor().ClaimAsync(10, Ct));
        await using (var db = MariaDbFixture.CreateContext(_connectionString, _alice))
        {
            await db.Articles.Where(a => a.Id == id).ExecuteDeleteAsync(Ct);
        }

        await Processor(FakeFetcher.Answering(FakeFetcher.Article())).FetchAsync(claim, Ct);

        await using var check = MariaDbFixture.CreateContext(_connectionString, _alice);
        Assert.False(await check.Articles.AnyAsync(Ct));
        Assert.False(await check.ArticleContents.AnyAsync(Ct));
    }

    private FetchQueueProcessor Processor(FakeFetcher? fetcher = null) =>
        new(Context(), fetcher ?? FakeFetcher.Answering(FakeFetcher.Article()), _clock, NullLogger<FetchQueueProcessor>.Instance);

    /// <summary>A context with no current user, like the background worker's. Disposed after the test.</summary>
    private LecternDbContext Context()
    {
        var context = MariaDbFixture.CreateContext(_connectionString, userId: null);
        _contexts.Add(context);
        return context;
    }

    private async Task<Guid> AddUserAsync()
    {
        var id = Guid.NewGuid();
        await using var db = MariaDbFixture.CreateContext(_connectionString, userId: null);
        db.Users.Add(new AppUser { Id = id, UserName = $"user-{id:N}" });
        await db.SaveChangesAsync(Ct);
        return id;
    }

    private async Task<long> AddArticleAsync(
        Guid userId, ArticleStatus status = ArticleStatus.Pending, DateTimeOffset? nextAttemptAt = null, int attempts = 0)
    {
        await using var db = MariaDbFixture.CreateContext(_connectionString, userId);
        var article = TestData.NewArticle(userId, $"https://example.com/{Guid.NewGuid():N}");
        article.Status = status;
        article.NextAttemptAt = status == ArticleStatus.Ready ? null : nextAttemptAt ?? Start;
        article.FetchAttempts = attempts;
        db.Articles.Add(article);
        await db.SaveChangesAsync(Ct);
        return article.Id;
    }

    private async Task<Article> LoadAsync(long id)
    {
        await using var db = MariaDbFixture.CreateContext(_connectionString, userId: null);
        return await db.Articles
            .IgnoreQueryFilters([LecternDbContext.UserIsolationFilter])
            .Include(a => a.Content)
            .AsNoTracking()
            .SingleAsync(a => a.Id == id, Ct);
    }
}
