using System.Collections.Concurrent;
using Grpc.Core;
using Lectern.Contracts.Fetcher;
using FetcherClient = Lectern.Contracts.Fetcher.Fetcher.FetcherClient;

namespace Lectern.Api.Tests.Fetching;

/// <summary>Answers Fetch calls without a Fetcher. <paramref name="answer"/> may throw an <see cref="RpcException"/>.</summary>
internal sealed class FakeFetcher(Func<FetchRequest, FetchResponse> answer) : FetcherClient
{
    public ConcurrentQueue<string> RequestedUrls { get; } = new();

    public override AsyncUnaryCall<FetchResponse> FetchAsync(FetchRequest request, CallOptions options)
    {
        RequestedUrls.Enqueue(request.Url);
        Task<FetchResponse> response;
        try
        {
            response = Task.FromResult(answer(request));
        }
        catch (RpcException error)
        {
            response = Task.FromException<FetchResponse>(error);
        }

        return new(response, Task.FromResult(new Metadata()), () => Status.DefaultSuccess, () => [], () => { });
    }

    public static FakeFetcher Answering(FetchResponse response) => new(_ => response);

    public static FakeFetcher Failing(StatusCode code) => new(_ => throw new RpcException(new Status(code, "fake")));

    public static FetchResponse Article(string title = "A title") => new()
    {
        Article = new FetchedArticle
        {
            FinalUrl = "https://example.com/final",
            Title = title,
            SiteName = "Example",
            Html = "<p>Body words here</p>",
            Text = "Body words here",
            WordCount = 3,
            ReadingMinutes = 1,
        },
    };

    public static FetchResponse Error(bool transient, string message = "The site did not answer.") =>
        new() { Error = new FetchError { Code = FetchErrorCode.Unreachable, Message = message, Transient = transient } };
}
