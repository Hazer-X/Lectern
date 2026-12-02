using System.Threading.Channels;

namespace Lectern.Api.Features.Imports;

/// <summary>One parsed import waiting to be written in batches.</summary>
public sealed record ImportWorkItem(long JobId, Guid UserId, IReadOnlyList<ImportedArticle> Items);

/// <summary>In-process handoff from <see cref="ImportEndpoints"/> to <see cref="ImportWorker"/>.</summary>
public sealed class ImportWorkChannel
{
    private readonly Channel<ImportWorkItem> _channel = Channel.CreateBounded<ImportWorkItem>(
        new BoundedChannelOptions(32) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });

    public ValueTask EnqueueAsync(ImportWorkItem item, CancellationToken cancellationToken) =>
        _channel.Writer.WriteAsync(item, cancellationToken);

    public IAsyncEnumerable<ImportWorkItem> ReadAllAsync(CancellationToken cancellationToken) =>
        _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>Processes uploaded imports in the background so large files return 202 and report live progress.</summary>
public sealed partial class ImportWorker(
    IServiceScopeFactory scopes, ImportWorkChannel channel, ILogger<ImportWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var work in channel.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<ImportProcessor>()
                    .ProcessAsync(work.JobId, work.UserId, work.Items, stoppingToken);
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                LogWorkerFailed(error, work.JobId);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Import worker failed while handling job {ImportJobId}.")]
    private partial void LogWorkerFailed(Exception error, long importJobId);
}
