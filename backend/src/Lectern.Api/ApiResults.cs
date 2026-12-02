namespace Lectern.Api;

/// <summary>ProblemDetails answers shared by the endpoints.</summary>
public static class ApiResults
{
    /// <summary>400 with one message for one field, the shape the client shows next to its form.</summary>
    public static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });

    public static IResult Conflict(string title) => Results.Problem(title: title, statusCode: StatusCodes.Status409Conflict);
}
