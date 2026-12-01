using System.Net;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;

namespace Lectern.Api.Tests.Auth;

public sealed class RateLimitTests(MariaDbFixture database)
{
    [Fact]
    public async Task Login_BeyondTheLimitPerMinute_Returns429()
    {
        await using var api = await LecternApiFactory.StartAsync(database, new() { ["Auth:AttemptsPerMinute"] = "3" });
        using var client = api.CreateApiClient();

        var statuses = new List<HttpStatusCode>();
        for (var attempt = 0; attempt < 4; attempt++)
        {
            statuses.Add((await client.LoginAsync("nobody", "whatever-password")).StatusCode);
        }

        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses);
    }
}
