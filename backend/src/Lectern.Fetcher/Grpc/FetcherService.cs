using System.Diagnostics;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using Lectern.Contracts.Fetcher;
using Lectern.Fetcher.Extraction;
using Lectern.Fetcher.Http;
using ContractErrorCode = Lectern.Contracts.Fetcher.FetchErrorCode;
using FetcherContract = Lectern.Contracts.Fetcher.Fetcher;
using HttpErrorCode = Lectern.Fetcher.Http.FetchErrorCode;

namespace Lectern.Fetcher.Grpc;

/// <summary>URL in, sanitized article or typed error out. Failures are answers, not gRPC errors.</summary>
public sealed class FetcherService(SafeHttpClient http) : FetcherContract.FetcherBase
{
    public override async Task<FetchResponse> Fetch(FetchRequest request, ServerCallContext context)
    {
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var url))
        {
            return Error(ContractErrorCode.InvalidUrl, "Not an absolute URL.", transient: false);
        }

        switch (await http.GetHtmlAsync(url, context.CancellationToken))
        {
            case FetchResult.Failure failure:
                return Error(ToContract(failure.Code), failure.Message, IsTransient(failure.Code));

            case FetchResult.Page page:
                return await ArticleExtractor.ExtractAsync(page.Body, page.Charset, page.FinalUrl, context.CancellationToken) switch
                {
                    ExtractionResult.Extracted extracted => new FetchResponse { Article = ToArticle(extracted.Article, page.FinalUrl) },
                    ExtractionResult.Unextractable unextractable => Error(ContractErrorCode.Unextractable, unextractable.Message, transient: false),
                    _ => throw new UnreachableException(),
                };

            default:
                throw new UnreachableException();
        }
    }

    private static FetchedArticle ToArticle(ExtractedArticle source, Uri finalUrl)
    {
        // Protobuf strings can't be null: optional fields are only set when there is a value.
        var article = new FetchedArticle
        {
            FinalUrl = finalUrl.AbsoluteUri,
            Html = source.Html,
            Text = source.Text,
            WordCount = source.WordCount,
            ReadingMinutes = source.ReadingMinutes,
            PublishedAt = source.PublishedAt is { } published ? Timestamp.FromDateTimeOffset(published) : null,
        };
        if (source.CanonicalUrl is { } canonicalUrl) article.CanonicalUrl = canonicalUrl;
        if (source.Title is { } title) article.Title = title;
        if (source.Byline is { } byline) article.Byline = byline;
        if (source.SiteName is { } siteName) article.SiteName = siteName;
        if (source.Excerpt is { } excerpt) article.Excerpt = excerpt;
        if (source.LeadImageUrl is { } leadImageUrl) article.LeadImageUrl = leadImageUrl;
        if (source.Language is { } language) article.Language = language;
        return article;
    }

    private static FetchResponse Error(ContractErrorCode code, string message, bool transient) =>
        new() { Error = new FetchError { Code = code, Message = message, Transient = transient } };

    private static bool IsTransient(HttpErrorCode code) =>
        code is HttpErrorCode.Timeout or HttpErrorCode.Unreachable or HttpErrorCode.ServerError;

    private static ContractErrorCode ToContract(HttpErrorCode code) => code switch
    {
        HttpErrorCode.Blocked => ContractErrorCode.Blocked,
        HttpErrorCode.NotFound => ContractErrorCode.NotFound,
        HttpErrorCode.Timeout => ContractErrorCode.Timeout,
        HttpErrorCode.TooLarge => ContractErrorCode.TooLarge,
        HttpErrorCode.UnsupportedType => ContractErrorCode.UnsupportedType,
        HttpErrorCode.TooManyRedirects => ContractErrorCode.TooManyRedirects,
        HttpErrorCode.Unreachable => ContractErrorCode.Unreachable,
        HttpErrorCode.ServerError => ContractErrorCode.ServerError,
        HttpErrorCode.HttpError => ContractErrorCode.HttpError,
        _ => throw new UnreachableException($"Unmapped fetch error code {code}."),
    };
}
