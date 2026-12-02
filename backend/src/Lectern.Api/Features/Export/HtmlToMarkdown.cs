using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Lectern.Api.Features.Export;

/// <summary>
/// Converts sanitized article HTML (already restricted to basic text, list, table, link and image tags) into clean
/// Markdown for archival export.
/// </summary>
public static partial class HtmlToMarkdown
{
    public static string Convert(string html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var document = new HtmlParser().ParseDocument($"<body>{html}</body>");
        var output = new StringBuilder();
        WriteChildren(document.Body!, output, listIndent: string.Empty);
        return BlankLines().Replace(output.ToString().Trim(), "\n\n");
    }

    private static void WriteChildren(INode parent, StringBuilder output, string listIndent)
    {
        foreach (var child in parent.ChildNodes)
        {
            WriteNode(child, output, listIndent);
        }
    }

    private static void WriteNode(INode node, StringBuilder output, string listIndent)
    {
        if (node is IText text)
        {
            output.Append(CollapseWhitespace(text.Text));
            return;
        }

        if (node is not IElement element)
        {
            return;
        }

        var tag = element.TagName.ToLowerInvariant();
        switch (tag)
        {
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                WriteBlock(output, $"{new string('#', tag[1] - '0')} {InlineText(element)}");
                break;
            case "p" or "figcaption":
                WriteBlock(output, InlineText(element));
                break;
            case "figure":
                WriteChildren(element, output, listIndent);
                break;
            case "blockquote":
                WriteBlockquote(element, output);
                break;
            case "pre":
                WriteCodeBlock(element, output);
                break;
            case "code":
                WriteInlineCode(element.TextContent, output);
                break;
            case "strong" or "b":
                WrapInline(element, "**", output);
                break;
            case "em" or "i":
                WrapInline(element, "*", output);
                break;
            case "s":
                WrapInline(element, "~~", output);
                break;
            case "a":
                WriteLink(element, output);
                break;
            case "img":
                WriteImage(element, output);
                break;
            case "ul":
                WriteList(element, ordered: false, output, listIndent);
                break;
            case "ol":
                WriteList(element, ordered: true, output, listIndent);
                break;
            case "hr":
                WriteBlock(output, "---");
                break;
            case "br":
                output.Append("  \n");
                break;
            case "table":
                WriteTable(element, output);
                break;
            default:
                WriteChildren(element, output, listIndent);
                break;
        }
    }

    private static void WriteBlock(StringBuilder output, string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0)
        {
            return;
        }

        EnsureBlankLine(output);
        output.Append(trimmed).Append("\n\n");
    }

    private static void WriteBlockquote(IElement element, StringBuilder output)
    {
        var inner = new StringBuilder();
        WriteChildren(element, inner, listIndent: string.Empty);
        var content = BlankLines().Replace(inner.ToString().Trim(), "\n\n");
        if (content.Length == 0)
        {
            return;
        }

        EnsureBlankLine(output);
        foreach (var line in content.Split('\n'))
        {
            output.Append(line.Length == 0 ? ">" : $"> {line}").Append('\n');
        }

        output.Append('\n');
    }

    private static void WriteCodeBlock(IElement element, StringBuilder output)
    {
        var code = element.TextContent.TrimEnd('\r', '\n');
        var fence = code.Contains("```", StringComparison.Ordinal) ? "~~~~" : "```";
        EnsureBlankLine(output);
        output.Append(fence).Append('\n').Append(code).Append('\n').Append(fence).Append("\n\n");
    }

    private static void WriteInlineCode(string text, StringBuilder output)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var ticks = text.Contains('`', StringComparison.Ordinal) ? "``" : "`";
        var pad = text.StartsWith('`') || text.EndsWith('`') ? " " : string.Empty;
        output.Append(ticks).Append(pad).Append(text).Append(pad).Append(ticks);
    }

    private static void WrapInline(IElement element, string marker, StringBuilder output)
    {
        var inner = InlineText(element);
        if (inner.Length > 0)
        {
            output.Append(marker).Append(inner).Append(marker);
        }
    }

    private static void WriteLink(IElement element, StringBuilder output)
    {
        var label = InlineText(element);
        var href = element.GetAttribute("href")?.Trim();
        if (string.IsNullOrEmpty(href))
        {
            output.Append(label);
            return;
        }

        output.Append('[').Append(label.Length > 0 ? label : href).Append("](").Append(href).Append(')');
    }

    private static void WriteImage(IElement element, StringBuilder output)
    {
        var src = element.GetAttribute("src")?.Trim();
        if (string.IsNullOrEmpty(src))
        {
            return;
        }

        var alt = (element.GetAttribute("alt") ?? string.Empty).Replace("]", "\\]", StringComparison.Ordinal);
        output.Append("![").Append(alt).Append("](").Append(src).Append(')');
    }

    private static void WriteList(IElement element, bool ordered, StringBuilder output, string indent)
    {
        if (indent.Length == 0)
        {
            EnsureBlankLine(output);
        }
        else if (output.Length > 0 && output[^1] != '\n')
        {
            output.Append('\n');
        }

        var index = 1;
        foreach (var item in element.Children.Where(c => c.TagName.Equals("LI", StringComparison.OrdinalIgnoreCase)))
        {
            var marker = ordered ? $"{index++}. " : "- ";
            var itemText = new StringBuilder();
            foreach (var child in item.ChildNodes)
            {
                if (child is IElement nested && nested.TagName is "UL" or "OL")
                {
                    WriteList(nested, nested.TagName == "OL", itemText, indent + "  ");
                }
                else
                {
                    WriteNode(child, itemText, indent + "  ");
                }
            }

            var line = itemText.ToString().Trim();
            if (line.Length > 0)
            {
                output.Append(indent).Append(marker).Append(line).Append('\n');
            }
        }

        if (indent.Length == 0)
        {
            output.Append('\n');
        }
    }

    private static void WriteTable(IElement table, StringBuilder output)
    {
        var rows = table.QuerySelectorAll("tr")
            .Select(tr => tr.Children
                .Where(c => c.TagName is "TH" or "TD")
                .Select(cell => InlineText(cell).Replace("|", "\\|", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal))
                .ToList())
            .Where(r => r.Count > 0)
            .ToList();
        if (rows.Count == 0)
        {
            return;
        }

        var width = rows.Max(r => r.Count);
        EnsureBlankLine(output);
        WriteTableRow(output, rows[0], width);
        output.Append('|');
        for (var i = 0; i < width; i++)
        {
            output.Append(" --- |");
        }

        output.Append('\n');
        foreach (var row in rows.Skip(1))
        {
            WriteTableRow(output, row, width);
        }

        output.Append('\n');
    }

    private static void WriteTableRow(StringBuilder output, List<string> row, int width)
    {
        output.Append('|');
        for (var i = 0; i < width; i++)
        {
            output.Append(' ').Append(i < row.Count ? row[i] : string.Empty).Append(" |");
        }

        output.Append('\n');
    }

    private static string InlineText(IElement element)
    {
        var inner = new StringBuilder();
        WriteChildren(element, inner, listIndent: string.Empty);
        return inner.ToString().Trim();
    }

    private static void EnsureBlankLine(StringBuilder output)
    {
        if (output.Length == 0)
        {
            return;
        }

        if (output[^1] != '\n')
        {
            output.Append("\n\n");
        }
        else if (output.Length < 2 || output[^2] != '\n')
        {
            output.Append('\n');
        }
    }

    private static string CollapseWhitespace(string text) => Whitespace().Replace(text, " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"\n{3,}")]
    private static partial Regex BlankLines();
}
