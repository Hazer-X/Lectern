using System.Text.Json;
using System.Text.Json.Nodes;
using Lectern.Api.Tests.Api;
using Lectern.Api.Tests.Data;

namespace Lectern.Api.Tests;

/// <summary>
/// backend/openapi.json is the committed API description the frontend generates its types from. This test fails when
/// it no longer matches the endpoints; UPDATE_OPENAPI=1 makes it rewrite the file instead.
/// </summary>
public sealed class OpenApiDocumentTests(MariaDbFixture database)
{
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true, NewLine = "\n" };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task CommittedDocument_MatchesTheApi()
    {
        await using var api = await LecternApiFactory.StartAsync(database);
        using var client = api.CreateApiClient();
        var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();
        var live = JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!.ToJsonString(Indented) + "\n";
        var path = Path.Combine(BackendFolder(), "openapi.json");

        if (Environment.GetEnvironmentVariable("UPDATE_OPENAPI") == "1")
        {
            await File.WriteAllTextAsync(path, live, Ct);
            return;
        }

        var committed = File.Exists(path) ? (await File.ReadAllTextAsync(path, Ct)).ReplaceLineEndings("\n") : "";
        Assert.True(
            committed == live,
            "backend/openapi.json doesn't match the endpoints. Regenerate it: set UPDATE_OPENAPI=1 and run this test, "
            + "then run 'npm run api:types' in frontend/.");
    }

    /// <summary>The folder holding Lectern.slnx, found from the test's output folder.</summary>
    private static string BackendFolder()
    {
        for (var folder = new DirectoryInfo(AppContext.BaseDirectory); folder is not null; folder = folder.Parent)
        {
            if (File.Exists(Path.Combine(folder.FullName, "Lectern.slnx")))
            {
                return folder.FullName;
            }
        }

        throw new InvalidOperationException("Lectern.slnx not found above the test output folder.");
    }
}
