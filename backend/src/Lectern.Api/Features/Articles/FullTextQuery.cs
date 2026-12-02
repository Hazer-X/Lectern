using System.Text.RegularExpressions;

namespace Lectern.Api.Features.Articles;

/// <summary>Turns what a user typed into a MariaDB boolean-mode FULLTEXT query.</summary>
public static partial class FullTextQuery
{
    public const int MaxLength = 200;

    private const int MaxWords = 10;

    /// <summary>
    /// Every word is required and matches as a prefix: "learn rust" becomes "+learn* +rust*". Only letters and digits
    /// are kept, so boolean-mode operators a user types (quotes, @, parentheses) can't break the query.
    /// Null when nothing searchable is left.
    /// </summary>
    public static string? From(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var terms = Word().Matches(text).Select(word => $"+{word.Value}*").Distinct().Take(MaxWords).ToList();
        return terms.Count == 0 ? null : string.Join(' ', terms);
    }

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex Word();
}
