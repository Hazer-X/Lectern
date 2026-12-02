using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Lectern.Fetcher.Extraction;

/// <summary>Plain text for search, word counts and metadata.</summary>
public static partial class PlainText
{
    /// <summary>Elements whose edges separate words: "&lt;h1&gt;Title&lt;/h1&gt;&lt;p&gt;Text" is "Title Text", not "TitleText".</summary>
    private static readonly HashSet<string> BlockElements = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "blockquote", "br", "caption", "dd", "div", "dl", "dt", "figcaption", "figure",
        "footer", "h1", "h2", "h3", "h4", "h5", "h6", "header", "hr", "li", "main", "nav", "ol", "p", "pre", "section",
        "table", "tbody", "td", "tfoot", "th", "thead", "tr", "ul",
    };

    /// <summary>The text of article HTML with whitespace collapsed. Inline elements don't split words.</summary>
    public static string FromHtml(string html)
    {
        using var document = HtmlFragment.Parse(html);
        var text = new StringBuilder();

        // Iterative, so deeply nested markup can't overflow the stack. A null node marks the end of a block element.
        var pending = new Stack<INode?>();
        PushChildren(pending, document.Body!);
        while (pending.TryPop(out var node))
        {
            switch (node)
            {
                case null:
                    text.Append(' ');
                    break;
                case IText textNode:
                    text.Append(textNode.Data);
                    break;
                case IElement element:
                    if (BlockElements.Contains(element.LocalName))
                    {
                        text.Append(' ');
                        pending.Push(null);
                    }

                    PushChildren(pending, element);
                    break;
            }
        }

        return Collapse(text.ToString());
    }

    /// <summary>Metadata is shown as plain text: whitespace collapsed and cut to the database column length.</summary>
    public static string? Limit(string? value, int maxLength)
    {
        var text = value is null ? string.Empty : Collapse(value);
        var length = Math.Min(text.Length, maxLength);

        // Never cut between the two halves of a character outside the Basic Multilingual Plane (e.g. an emoji).
        if (length < text.Length && length > 0 && char.IsHighSurrogate(text[length - 1]))
        {
            length--;
        }

        return length == 0 ? null : text[..length];
    }

    public static int CountWords(string text) => text.Length == 0 ? 0 : Whitespace().Split(text).Length;

    private static string Collapse(string text) => Whitespace().Replace(text, " ").Trim();

    private static void PushChildren(Stack<INode?> pending, INode parent)
    {
        for (var i = parent.ChildNodes.Length - 1; i >= 0; i--)
        {
            pending.Push(parent.ChildNodes[i]);
        }
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
