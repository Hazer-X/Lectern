using System.Diagnostics;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static Lectern.Api.ApiResults;
using static Lectern.Api.Features.Articles.ArticleEndpoints;

namespace Lectern.Api.Features.Tags;

/// <summary>
/// The user's tags, and the tags on an article. Names compare like the database collation does (case- and
/// accent-insensitive), so "Rust" and "rust" are one tag.
/// </summary>
public static class TagEndpoints
{
    public const int MaxTagsPerArticle = 50;

    public sealed record TagRequest(string? Name);

    public sealed record TagSummary(long Id, string Name, int ArticleCount);

    /// <summary>The article's complete set of tags; tags not listed are removed from it.</summary>
    public sealed record SetArticleTagsRequest(IReadOnlyList<long>? TagIds);

    public static void MapTagEndpoints(this IEndpointRouteBuilder app)
    {
        var tags = app.MapGroup("/api/tags");
        tags.MapGet("/", ListAsync);
        tags.MapPost("/", CreateAsync);
        tags.MapPatch("/{id:long}", RenameAsync).ProducesProblem(StatusCodes.Status409Conflict);
        tags.MapDelete("/{id:long}", DeleteAsync);
        app.MapPut("/api/articles/{id:long}/tags", SetArticleTagsAsync).ProducesProblem(StatusCodes.Status409Conflict);
    }

    private static Task<List<TagSummary>> ListAsync(LecternDbContext db, CancellationToken cancellationToken) =>
        ToSummaries(db.Tags.OrderBy(t => t.Name), db).ToListAsync(cancellationToken);

    /// <summary>201 with the new tag, or 200 with the existing one of that name: creating a tag twice is harmless.</summary>
    private static async Task<Results<Created<TagSummary>, Ok<TagSummary>, ValidationProblem>> CreateAsync(
        TagRequest request, LecternDbContext db, ICurrentUser currentUser, CancellationToken cancellationToken)
    {
        if (CleanName(request.Name) is not { } name)
        {
            return InvalidName();
        }

        if (await FindByNameAsync(db, name, cancellationToken) is { } existing)
        {
            return TypedResults.Ok(await SummaryAsync(db, existing.Id, cancellationToken));
        }

        var tag = new Tag { UserId = currentUser.RequireUserId(), Name = name };
        db.Tags.Add(tag);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (DbErrors.IsDuplicateKey(error))
        {
            // A concurrent request created it first.
            db.ChangeTracker.Clear();
            var winner = await FindByNameAsync(db, name, cancellationToken) ?? throw new InvalidOperationException("The duplicate tag vanished.", error);
            return TypedResults.Ok(await SummaryAsync(db, winner.Id, cancellationToken));
        }

        return TypedResults.Created($"/api/tags/{tag.Id}", new TagSummary(tag.Id, tag.Name, ArticleCount: 0));
    }

    private static async Task<Results<Ok<TagSummary>, ValidationProblem, NotFound, ProblemHttpResult>> RenameAsync(
        long id, TagRequest request, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (CleanName(request.Name) is not { } name)
        {
            return InvalidName();
        }

        if (await db.Tags.SingleOrDefaultAsync(t => t.Id == id, cancellationToken) is not { } tag)
        {
            return TypedResults.NotFound();
        }

        // Changing only the case of the name finds the tag itself, which is fine.
        if (await FindByNameAsync(db, name, cancellationToken) is { } other && other.Id != id)
        {
            return NameTaken();
        }

        tag.Name = name;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (DbErrors.IsDuplicateKey(error))
        {
            return NameTaken();
        }

        return TypedResults.Ok(await SummaryAsync(db, id, cancellationToken));
    }

    /// <summary>Also removes the tag from every article (cascading foreign key).</summary>
    private static async Task<Results<NoContent, NotFound>> DeleteAsync(long id, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (await db.Tags.Where(t => t.Id == id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<ArticleSummary>, ValidationProblem, NotFound, ProblemHttpResult>> SetArticleTagsAsync(
        long id, SetArticleTagsRequest request, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (request.TagIds is null)
        {
            return Invalid("tagIds", "Send the list of tag ids, or an empty list to remove all tags.");
        }

        var wanted = request.TagIds.Distinct().ToHashSet();
        if (wanted.Count > MaxTagsPerArticle)
        {
            return Invalid("tagIds", $"An article can have at most {MaxTagsPerArticle} tags.");
        }

        if (await db.Articles.Include(a => a.ArticleTags).SingleOrDefaultAsync(a => a.Id == id, cancellationToken) is not { } article)
        {
            return TypedResults.NotFound();
        }

        // Another user's tag ids are invisible here, so they count as unknown.
        if (await db.Tags.CountAsync(t => wanted.Contains(t.Id), cancellationToken) != wanted.Count)
        {
            return Invalid("tagIds", "One or more tags don't exist. Reload your tags and try again.");
        }

        foreach (var removed in article.ArticleTags.Where(t => !wanted.Contains(t.TagId)).ToList())
        {
            article.ArticleTags.Remove(removed);
        }

        foreach (var tagId in wanted.Except(article.ArticleTags.Select(t => t.TagId)))
        {
            article.ArticleTags.Add(new ArticleTag { UserId = article.UserId, ArticleId = article.Id, TagId = tagId });
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException error) when (DbErrors.IsDuplicateKey(error))
        {
            return Conflict("The article's tags changed at the same time. Reload it and try again.");
        }

        return TypedResults.Ok(await ArticleEndpoints.FindSummaryAsync(db, id, cancellationToken) ?? throw new UnreachableException());
    }

    /// <summary>Projects last: EF can't translate filters on the TagSummary constructor.</summary>
    private static IQueryable<TagSummary> ToSummaries(IQueryable<Tag> tags, LecternDbContext db) =>
        tags.Select(t => new TagSummary(t.Id, t.Name, db.ArticleTags.Count(at => at.TagId == t.Id)));

    private static Task<TagSummary> SummaryAsync(LecternDbContext db, long id, CancellationToken cancellationToken) =>
        ToSummaries(db.Tags.Where(t => t.Id == id), db).SingleAsync(cancellationToken);

    /// <summary>Compared by the database, so the collation decides what counts as the same name.</summary>
    private static Task<Tag?> FindByNameAsync(LecternDbContext db, string name, CancellationToken cancellationToken) =>
        db.Tags.FirstOrDefaultAsync(t => t.Name == name, cancellationToken);

    /// <summary>Trimmed; null if empty, too long or containing control characters.</summary>
    private static string? CleanName(string? name)
    {
        var trimmed = name?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > Tag.MaxNameLength || trimmed.Any(char.IsControl) ? null : trimmed;
    }

    private static ValidationProblem InvalidName() => Invalid("name", $"Give the tag a name of 1 to {Tag.MaxNameLength} characters.");

    private static ProblemHttpResult NameTaken() => Conflict("You already have a tag with that name.");
}
