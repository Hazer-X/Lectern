using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Lectern.Api.Features.Auth;

namespace Lectern.Api.Tests.Api;

/// <summary>Talks to the Api like the SPA does: cookies, plus a fresh anti-forgery token on every state-changing call.</summary>
public sealed class ApiClient(HttpClient http) : IDisposable
{
    /// <summary>The Api's JSON: web defaults, enums as strings.</summary>
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public Task<HttpResponseMessage> GetAsync(string path, string? bearerToken = null) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Get, path), bearerToken);

    public async Task<HttpResponseMessage> PostAsync(string path, object? body = null) =>
        await SendAsync(await WithAntiforgeryAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) }));

    /// <summary>Like a script or another site would: no anti-forgery header, optionally an API token.</summary>
    public Task<HttpResponseMessage> PostWithoutAntiforgeryAsync(string path, object? body = null, string? bearerToken = null) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) }, bearerToken);

    public async Task<HttpResponseMessage> PutAsync(string path, object body) =>
        await SendAsync(await WithAntiforgeryAsync(new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) }));

    public async Task<HttpResponseMessage> PatchAsync(string path, object body) =>
        await SendAsync(await WithAntiforgeryAsync(new HttpRequestMessage(HttpMethod.Patch, path) { Content = JsonContent.Create(body) }));

    /// <summary>Sends <paramref name="json"/> exactly as written, including JSON a serializer would refuse to write.</summary>
    public async Task<HttpResponseMessage> SendJsonAsync(HttpMethod method, string path, string json) =>
        await SendAsync(await WithAntiforgeryAsync(new HttpRequestMessage(method, path) { Content = new StringContent(json, Encoding.UTF8, "application/json") }));

    public async Task<HttpResponseMessage> PostMultipartAsync(string path, MultipartFormDataContent content) =>
        await SendAsync(await WithAntiforgeryAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = content }));

    public Task<HttpResponseMessage> PostMultipartWithoutAntiforgeryAsync(string path, MultipartFormDataContent content, string? bearerToken = null) =>
        SendAsync(new HttpRequestMessage(HttpMethod.Post, path) { Content = content }, bearerToken);

    public async Task<HttpResponseMessage> DeleteAsync(string path) =>
        await SendAsync(await WithAntiforgeryAsync(new HttpRequestMessage(HttpMethod.Delete, path)));

    public Task<HttpResponseMessage> RegisterAsync(string userName, string password) =>
        PostAsync("/api/auth/register", new AuthEndpoints.RegisterRequest(userName, password));

    public Task<HttpResponseMessage> LoginAsync(string userName, string password) =>
        PostAsync("/api/auth/login", new AuthEndpoints.LoginRequest(userName, password, RememberMe: false));

    /// <summary>The signed-in user's id.</summary>
    public async Task<Guid> UserIdAsync() => (await ReadAsync<AuthEndpoints.UserResponse>(await GetAsync("/api/auth/me"))).Id;

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    public void Dispose() => http.Dispose();

    private async Task<HttpRequestMessage> WithAntiforgeryAsync(HttpRequestMessage request)
    {
        var token = await ReadAsync<AuthEndpoints.AntiforgeryTokenResponse>(await GetAsync("/api/auth/antiforgery"));
        request.Headers.Add(AntiforgeryValidationMiddleware.HeaderName, token.Token);
        return request;
    }

    /// <summary>Any request as given, e.g. with conditional headers.</summary>
    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string? bearerToken = null)
    {
        if (bearerToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        }

        return http.SendAsync(request, Ct);
    }
}
