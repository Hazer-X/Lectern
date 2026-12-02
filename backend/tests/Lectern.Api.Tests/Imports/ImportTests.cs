using System.Net;
using System.Text;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Lectern.Api.Features.Fetching;
using Lectern.Api.Features.Imports;
using Lectern.Api.Features.Tokens;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Lectern.Api.Tests.Imports;

public sealed class ImportTests(MariaDbFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Upload_WithoutAntiforgeryToken_IsRejected()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = await api.CreateSignedInClientAsync("alice");

        using var form = BuildUpload("urllist", "urls.txt", "https://example.com/a\n");
        var response = await client.PostMultipartWithoutAntiforgeryAsync("/api/imports", form);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Imports_RequireCookieSession_AndRejectApiTokens()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var anon = api.CreateApiClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/imports")).StatusCode);

        using var alice = await api.CreateSignedInClientAsync("alice");
        var createdToken = await ApiClient.ReadAsync<TokenEndpoints.CreatedTokenResponse>(
            await alice.PostAsync("/api/tokens", new TokenEndpoints.CreateTokenRequest("script")));

        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/api/imports", createdToken.Token)).StatusCode);
        using var form = BuildUpload("urllist", "urls.txt", "https://example.com/a\n");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.PostMultipartWithoutAntiforgeryAsync("/api/imports", form, createdToken.Token)).StatusCode);
    }

    [Fact]
    public async Task Upload_OverTenMegabytes_ReturnsPayloadTooLarge()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = await api.CreateSignedInClientAsync("alice");

        var oversized = new byte[ImportLimits.MaxUploadBytes + 1024];
        Array.Fill(oversized, (byte)'a');
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent("urllist"), "source");
        form.Add(new ByteArrayContent(oversized), "file", "huge.txt");

        var response = await client.PostMultipartAsync("/api/imports", form);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task PocketImport_PreservesSavedDateArchivedStatusTitleAndTags_AndDeduplicates()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = await api.CreateSignedInClientAsync("alice");

        // Pre-save one link and archive it so we can verify import neither duplicates nor un-archives it.
        var existing = await ApiClient.ReadAsync<ArticleEndpoints.ArticleSummary>(
            await client.PostAsync("/api/articles", new ArticleEndpoints.SaveArticleRequest("https://example.com/existing")));
        await client.PatchAsync($"/api/articles/{existing.Id}", new ArticleEndpoints.UpdateArticleRequest(IsArchived: true, IsFavorite: null, ProgressPercent: null));

        const string csv = """
            title,url,time_added,cursor,tags,status
            Existing Article,https://example.com/existing?utm_source=pocket,1600000000,c1,from-pocket,unread
            Inbox Link,https://example.com/inbox,1700000000,c2,rust|web,unread
            Old Archived,https://example.com/archived,1500000000,c3,history,archive
            Bad Link,ftp://not-http.example/file,1700000000,c4,,unread
            """;

        using var form = BuildUpload("pocket", "pocket.csv", csv);
        var startResponse = await client.PostMultipartAsync("/api/imports", form);
        Assert.Equal(HttpStatusCode.Accepted, startResponse.StatusCode);

        var started = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(startResponse);
        var completed = await WaitForCompletionAsync(client, started.Id);

        Assert.Equal(ImportStatus.Completed, completed.Status);
        Assert.Equal(4, completed.Total);
        Assert.Equal(4, completed.Processed);
        Assert.Equal(1, completed.Failed);
        Assert.Equal(2, completed.ArticlesPending);

        var inbox = await ApiClient.ReadAsync<ArticleEndpoints.ArticlePage>(await client.GetAsync("/api/articles?view=inbox"));
        var inboxArticle = Assert.Single(inbox.Items);
        Assert.Equal("https://example.com/inbox", inboxArticle.Url);
        Assert.Equal("Inbox Link", inboxArticle.Title);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), inboxArticle.SavedAt);
        Assert.Equal(["rust", "web"], inboxArticle.Tags.Select(t => t.Name));

        var archive = await ApiClient.ReadAsync<ArticleEndpoints.ArticlePage>(await client.GetAsync("/api/articles?view=archive"));
        Assert.Equal(2, archive.Items.Count);
        var archivedExisting = archive.Items.Single(a => a.Id == existing.Id);
        Assert.True(archivedExisting.IsArchived);
        Assert.Equal(["from-pocket"], archivedExisting.Tags.Select(t => t.Name));

        var archivedNew = archive.Items.Single(a => a.Url == "https://example.com/archived");
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1500000000), archivedNew.SavedAt);
        Assert.Equal(["history"], archivedNew.Tags.Select(t => t.Name));
    }

    [Fact]
    public async Task TwoThousandRowImport_ProcessesInBatchesAndUpdatesProgress()
    {
        var connectionString = await database.CreateMigratedDatabaseAsync();
        var userId = Guid.NewGuid();
        await using (var setupDb = MariaDbFixture.CreateContext(connectionString, userId: null))
        {
            setupDb.Users.Add(new AppUser { Id = userId, UserName = $"user-{userId:N}" });
            await setupDb.SaveChangesAsync(Ct);
        }

        var optionsBuilder = new DbContextOptionsBuilder<Lectern.Api.Data.LecternDbContext>();
        Lectern.Api.Data.DatabaseSetup.UseMariaDb(optionsBuilder, connectionString);

        long jobId;
        await using (var db = MariaDbFixture.CreateContext(connectionString, userId))
        {
            var job = new ImportJob
            {
                UserId = userId,
                Source = ImportSource.Pocket,
                Status = ImportStatus.Pending,
                Total = 2000,
                CreatedAt = DateTimeOffset.UtcNow,
            };
            db.ImportJobs.Add(job);
            await db.SaveChangesAsync(Ct);
            jobId = job.Id;
        }

        var items = Enumerable.Range(1, 2000)
            .Select(i => new ImportedArticle(
                $"https://example.com/post/{i}",
                $"Post {i}",
                DateTimeOffset.FromUnixTimeSeconds(1700000000 + i),
                IsArchived: i % 2 == 0,
                IsFavorite: i % 10 == 0,
                Tags: i % 5 == 0 ? ["batch"] : []))
            .ToList();

        var observedProgress = new List<int>();
        var processor = new ImportProcessor(
            optionsBuilder.Options,
            TimeProvider.System,
            new FetchQueueSignal(),
            NullLogger<ImportProcessor>.Instance);

        await processor.ProcessAsync(
            jobId,
            userId,
            items,
            Ct,
            batchSize: 200,
            onBatchCompleted: async _ =>
            {
                await using var checkDb = MariaDbFixture.CreateContext(connectionString, userId);
                var current = await checkDb.ImportJobs.SingleAsync(j => j.Id == jobId, Ct);
                Assert.Equal(ImportStatus.Running, current.Status);
                observedProgress.Add(current.Processed);
            });

        Assert.Equal([200, 400, 600, 800, 1000, 1200, 1400, 1600, 1800, 2000], observedProgress);

        await using (var verifyDb = MariaDbFixture.CreateContext(connectionString, userId))
        {
            var finished = await verifyDb.ImportJobs.SingleAsync(j => j.Id == jobId, Ct);
            Assert.Equal(ImportStatus.Completed, finished.Status);
            Assert.Equal(2000, finished.Processed);
            Assert.Equal(0, finished.Failed);
            Assert.Equal(2000, await verifyDb.Articles.CountAsync(Ct));
            Assert.Equal(1000, await verifyDb.Articles.CountAsync(a => a.IsArchived, Ct));
            Assert.Equal(200, await verifyDb.Articles.CountAsync(a => a.IsFavorite, Ct));
        }
    }

    [Fact]
    public async Task TwoThousandRowImport_ThroughHttpEndpoint_CompletesAndReportsProgress()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = await api.CreateSignedInClientAsync("alice");

        var sb = new StringBuilder();
        sb.AppendLine("title,url,time_added,cursor,tags,status");
        for (var i = 1; i <= 2000; i++)
        {
            sb.Append("Article ").Append(i).Append(",https://example.com/item/").Append(i)
                .Append(',').Append(1700000000 + i).Append(",c").Append(i).Append(",bulk,unread\n");
        }

        using var form = BuildUpload("pocket", "pocket-2000.csv", sb.ToString());
        var start = await client.PostMultipartAsync("/api/imports", form);
        Assert.Equal(HttpStatusCode.Accepted, start.StatusCode);

        var job = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(start);
        var finished = await WaitForCompletionAsync(client, job.Id);

        Assert.Equal(ImportStatus.Completed, finished.Status);
        Assert.Equal(2000, finished.Total);
        Assert.Equal(2000, finished.Processed);
        Assert.Equal(0, finished.Failed);
        Assert.Equal(2000, finished.ArticlesPending);

        var list = await ApiClient.ReadAsync<List<ImportEndpoints.ImportJobResponse>>(await client.GetAsync("/api/imports"));
        Assert.Contains(list, j => j.Id == job.Id && j.Status == ImportStatus.Completed);
    }

    [Fact]
    public async Task ImportJobs_AreIsolatedPerUser()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new Dictionary<string, string> { ["Auth:RegistrationEnabled"] = "true" });
        using var alice = await api.CreateSignedInClientAsync("alice");
        using var bob = await api.CreateSignedInClientAsync("bob");

        using var form = BuildUpload("urllist", "urls.txt", "https://example.com/private\n");
        var started = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(
            await alice.PostMultipartAsync("/api/imports", form));
        await WaitForCompletionAsync(alice, started.Id);

        Assert.Equal(HttpStatusCode.NotFound, (await bob.GetAsync($"/api/imports/{started.Id}")).StatusCode);
        var bobJobs = await ApiClient.ReadAsync<List<ImportEndpoints.ImportJobResponse>>(await bob.GetAsync("/api/imports"));
        Assert.Empty(bobJobs);
    }

    private static MultipartFormDataContent BuildUpload(string source, string fileName, string content)
    {
        var form = new MultipartFormDataContent();
        form.Add(new StringContent(source), "source");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(content)), "file", fileName);
        return form;
    }

    private static async Task<ImportEndpoints.ImportJobResponse> WaitForCompletionAsync(ApiClient client, long jobId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var job = await ApiClient.ReadAsync<ImportEndpoints.ImportJobResponse>(await client.GetAsync($"/api/imports/{jobId}"));
            if (job.Status is ImportStatus.Completed or ImportStatus.Failed)
            {
                return job;
            }

            await Task.Delay(50, Ct);
        }

        throw new TimeoutException($"Import job {jobId} did not finish in time.");
    }
}
