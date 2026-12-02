using Microsoft.AspNetCore.Http.HttpResults;

namespace Lectern.Api;

/// <summary>ProblemDetails answers shared by the endpoints. Typed, so they show up in the OpenAPI document.</summary>
public static class ApiResults
{
    /// <summary>400 with one message for one field, the shape the client shows next to its form.</summary>
    public static ValidationProblem Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    public static ProblemHttpResult Conflict(string title) => TypedResults.Problem(title: title, statusCode: StatusCodes.Status409Conflict);
}
