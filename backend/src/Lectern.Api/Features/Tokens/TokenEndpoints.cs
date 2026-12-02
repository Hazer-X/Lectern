using Lectern.Api.Data;
using Lectern.Api.Features.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace Lectern.Api.Features.Tokens;

/// <summary>Manage personal API tokens. Cookie sign-in only: a token can't be used to create or list tokens.</summary>
public static class TokenEndpoints
{
    public const int MaxNameLength = 100;

    public sealed record CreateTokenRequest(string? Name);
    public sealed record TokenResponse(long Id, string Name, DateTimeOffset CreatedAt, DateTimeOffset? LastUsedAt);

    /// <summary>The only response that ever contains the raw token.</summary>
    public sealed record CreatedTokenResponse(long Id, string Name, string Token);

    public static void MapTokenEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/tokens");
        group.MapGet("/", ListAsync);
        group.MapPost("/", CreateAsync);
        group.MapDelete("/{id:long}", RevokeAsync);
    }

    private static Task<List<TokenResponse>> ListAsync(LecternDbContext db, CancellationToken cancellationToken) =>
        db.ApiTokens
            .OrderByDescending(t => t.CreatedAt)
            .Select(t => new TokenResponse(t.Id, t.Name, t.CreatedAt, t.LastUsedAt))
            .ToListAsync(cancellationToken);

    private static async Task<Results<Ok<CreatedTokenResponse>, ValidationProblem>> CreateAsync(
        CreateTokenRequest request, LecternDbContext db, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        var name = request.Name?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength)
        {
            return ApiResults.Invalid("name", $"A name of 1 to {MaxNameLength} characters is required.");
        }

        var (secret, hash) = ApiTokenSecret.Create();
        var token = new ApiToken { UserId = currentUser.RequireUserId(), Name = name, TokenHash = hash, CreatedAt = DateTimeOffset.UtcNow };
        db.ApiTokens.Add(token);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(new CreatedTokenResponse(token.Id, token.Name, secret));
    }

    /// <summary>Deleting the row revokes the token immediately. Another user's token id looks like a missing one.</summary>
    private static async Task<Results<NoContent, NotFound>> RevokeAsync(long id, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (await db.ApiTokens.Where(t => t.Id == id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.NoContent();
    }
}
