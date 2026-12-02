using FetcherClient = Lectern.Contracts.Fetcher.Fetcher.FetcherClient;

namespace Lectern.Api.Features.Fetching;

public sealed class FetchQueueOptions
{
    public const string Section = "FetchQueue";

    public bool Enabled { get; set; } = true;

    /// <summary>How many fetches run at once; also how many articles one claim takes.</summary>
    public int Parallelism { get; set; } = 4;
}

public static class FetchQueueSetup
{
    /// <summary>A reply carries both the HTML and the text of a page of up to 5 MB; gRPC's default limit is 4 MB.</summary>
    private const int MaxReplyBytes = 16 * 1024 * 1024;

    public static IServiceCollection AddFetchQueue(this IServiceCollection services)
    {
        services.AddGrpcClient<FetcherClient>((provider, options) => options.Address = FetcherAddress(provider))
            .ConfigureChannel(channel => channel.MaxReceiveMessageSize = MaxReplyBytes);

        services.AddOptions<FetchQueueOptions>()
            .BindConfiguration(FetchQueueOptions.Section)
            .Validate(options => options.Parallelism is >= 1 and <= 32, "FetchQueue:Parallelism must be between 1 and 32.")
            .ValidateOnStart();
        services.AddSingleton<FetchQueueSignal>();
        services.AddScoped<FetchQueueProcessor>();
        services.AddHostedService<FetchQueueWorker>();
        return services;
    }

    public static Uri FetcherAddress(IServiceProvider provider) =>
        new(provider.GetRequiredService<IConfiguration>()["Fetcher:Address"]
            ?? throw new InvalidOperationException("Fetcher:Address is not configured."));
}
