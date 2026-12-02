using System.Diagnostics.CodeAnalysis;
using System.Linq.Expressions;
using Lectern.Api.Data;
using Lectern.Api.Features.Articles;
using Lectern.Api.Features.Auth;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using static Lectern.Api.ApiResults;

namespace Lectern.Api.Features.Highlights;

/// <summary>Highlights and notes on an article's text.</summary>
public static class HighlightEndpoints
{
    /// <summary>
    /// <see cref="Quote"/> is the article text from <see cref="StartOffset"/> to <see cref="EndOffset"/>, so the
    /// offsets must span exactly its length. The color defaults to yellow.
    /// </summary>
    public sealed record CreateHighlightRequest(
        string? Quote,
        string? Prefix,
        string? Suffix,
        int? StartOffset,
        int? EndOffset,
        HighlightColor? Color,
        string? Note);

    /// <summary>Only the fields that are present change. An empty note removes it.</summary>
    public sealed record UpdateHighlightRequest(HighlightColor? Color, string? Note);

    public sealed record HighlightResponse(
        long Id,
        long ArticleId,
        string Quote,
        string? Prefix,
        string? Suffix,
        int StartOffset,
        int EndOffset,
        HighlightColor Color,
        string? Note,
        DateTimeOffset CreatedAt);

    private static readonly Expression<Func<Highlight, HighlightResponse>> ToResponse = h => new HighlightResponse(
        h.Id, h.ArticleId, h.Quote, h.Prefix, h.Suffix, h.StartOffset, h.EndOffset, h.Color, h.Note, h.CreatedAt);

    /// <summary>Read back from the database, so every answer shows the stored values (e.g. times to the microsecond).</summary>
    private static Task<HighlightResponse> FindResponseAsync(LecternDbContext db, long id, CancellationToken cancellationToken) =>
        db.Highlights.Where(h => h.Id == id).Select(ToResponse).SingleAsync(cancellationToken);

    public static void MapHighlightEndpoints(this IEndpointRouteBuilder app)
    {
        var articleHighlights = app.MapGroup("/api/articles/{id:long}/highlights");
        articleHighlights.MapGet("/", ListAsync);
        articleHighlights.MapPost("/", CreateAsync).ProducesProblem(StatusCodes.Status409Conflict);

        var highlights = app.MapGroup("/api/highlights");
        highlights.MapPatch("/{id:long}", UpdateAsync);
        highlights.MapDelete("/{id:long}", DeleteAsync);
    }

    /// <summary>In the order they appear in the text.</summary>
    private static async Task<Results<Ok<List<HighlightResponse>>, NotFound>> ListAsync(
        long id, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (!await db.Articles.AnyAsync(a => a.Id == id, cancellationToken))
        {
            return TypedResults.NotFound();
        }

        var highlights = await db.Highlights
            .Where(h => h.ArticleId == id)
            .OrderBy(h => h.StartOffset)
            .ThenBy(h => h.Id)
            .Select(ToResponse)
            .ToListAsync(cancellationToken);
        return TypedResults.Ok(highlights);
    }

    /// <summary>409 while the article has no text yet, or when it already has the most highlights allowed.</summary>
    private static async Task<Results<Created<HighlightResponse>, ValidationProblem, NotFound, ProblemHttpResult>> CreateAsync(
        long id,
        CreateHighlightRequest request,
        LecternDbContext db,
        ICurrentUser currentUser,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        if (!TryCreate(request, out var highlight, out var invalid))
        {
            return invalid;
        }

        var status = await db.Articles.Where(a => a.Id == id).Select(a => (ArticleStatus?)a.Status).SingleOrDefaultAsync(cancellationToken);
        if (status is null)
        {
            return TypedResults.NotFound();
        }

        if (status != ArticleStatus.Ready)
        {
            return Conflict("This article hasn't been fetched yet, so it has no text to highlight.");
        }

        // Concurrent requests can pass this check together and go slightly over; the limit only stops runaway clients.
        if (await db.Highlights.CountAsync(h => h.ArticleId == id, cancellationToken) >= Highlight.MaxPerArticle)
        {
            return Conflict($"An article can have at most {Highlight.MaxPerArticle} highlights.");
        }

        highlight.UserId = currentUser.RequireUserId();
        highlight.ArticleId = id;
        highlight.CreatedAt = timeProvider.GetUtcNow();
        db.Highlights.Add(highlight);
        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Created($"/api/highlights/{highlight.Id}", await FindResponseAsync(db, highlight.Id, cancellationToken));
    }

    private static async Task<Results<Ok<HighlightResponse>, ValidationProblem, NotFound>> UpdateAsync(
        long id, UpdateHighlightRequest request, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (request.Color is { } color && !Enum.IsDefined(color))
        {
            return InvalidColor();
        }

        if (CleanNote(request.Note, out var note) is { } invalidNote)
        {
            return invalidNote;
        }

        if (await db.Highlights.SingleOrDefaultAsync(h => h.Id == id, cancellationToken) is not { } highlight)
        {
            return TypedResults.NotFound();
        }

        highlight.Color = request.Color ?? highlight.Color;
        if (request.Note is not null)
        {
            highlight.Note = note;
        }

        await db.SaveChangesAsync(cancellationToken);
        return TypedResults.Ok(await FindResponseAsync(db, id, cancellationToken));
    }

    private static async Task<Results<NoContent, NotFound>> DeleteAsync(long id, LecternDbContext db, CancellationToken cancellationToken)
    {
        if (await db.Highlights.Where(h => h.Id == id).ExecuteDeleteAsync(cancellationToken) == 0)
        {
            return TypedResults.NotFound();
        }

        return TypedResults.NoContent();
    }

    /// <summary>The highlight the request describes, still without its user, article and time; or why it can't be one.</summary>
    private static bool TryCreate(
        CreateHighlightRequest request,
        [NotNullWhen(true)] out Highlight? highlight,
        [NotNullWhen(false)] out ValidationProblem? problem)
    {
        highlight = null;
        if (request.Quote is not { } quote || string.IsNullOrWhiteSpace(quote) || quote.Length > Highlight.MaxQuoteLength)
        {
            problem = Invalid("quote", $"Highlight between 1 and {Highlight.MaxQuoteLength} characters of text.");
            return false;
        }

        if (request.StartOffset is not ({ } start and >= 0))
        {
            problem = Invalid("startOffset", "The start must be zero or more.");
            return false;
        }

        // long, so a start near int.MaxValue can't overflow into a match.
        if (request.EndOffset is not { } end || end != (long)start + quote.Length)
        {
            problem = Invalid("endOffset", "The end must be the start plus the length of the quote.");
            return false;
        }

        if (request.Prefix?.Length > Highlight.MaxContextLength || request.Suffix?.Length > Highlight.MaxContextLength)
        {
            problem = InvalidContext(request.Prefix?.Length > Highlight.MaxContextLength ? "prefix" : "suffix");
            return false;
        }

        // Enums also bind from numbers, so an undefined value like 7 has to be refused here.
        if (request.Color is { } color && !Enum.IsDefined(color))
        {
            problem = InvalidColor();
            return false;
        }

        problem = CleanNote(request.Note, out var note);
        if (problem is not null)
        {
            return false;
        }

        highlight = new Highlight
        {
            Quote = quote,
            Prefix = NullIfEmpty(request.Prefix),
            Suffix = NullIfEmpty(request.Suffix),
            StartOffset = start,
            EndOffset = end,
            Color = request.Color ?? HighlightColor.Yellow,
            Note = note,
        };
        return true;
    }

    /// <summary>Trims the note; empty becomes null. Returns the problem when it is too long.</summary>
    private static ValidationProblem? CleanNote(string? note, out string? cleaned)
    {
        cleaned = NullIfEmpty(note?.Trim());
        return cleaned?.Length > Highlight.MaxNoteLength
            ? Invalid("note", $"A note can have at most {Highlight.MaxNoteLength} characters.")
            : null;
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static ValidationProblem InvalidContext(string field) =>
        Invalid(field, $"Send at most {Highlight.MaxContextLength} characters of text around the quote.");

    private static ValidationProblem InvalidColor() => Invalid("color", "Choose yellow, green, blue or pink.");
}
