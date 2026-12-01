using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;

namespace Lectern.Fetcher.Extraction;

public static class HtmlFragment
{
    /// <summary>Parses article HTML as the content of an otherwise empty document's body.</summary>
    public static IHtmlDocument Parse(string html)
    {
        var document = new HtmlParser().ParseDocument(string.Empty);
        document.Body!.InnerHtml = html;
        return document;
    }
}
