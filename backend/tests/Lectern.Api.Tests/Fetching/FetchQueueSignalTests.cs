using System.Diagnostics;
using Lectern.Api.Features.Fetching;

namespace Lectern.Api.Tests.Fetching;

public sealed class FetchQueueSignalTests
{
    private static readonly TimeSpan Long = TimeSpan.FromMinutes(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Wait_AfterANotify_ReturnsAtOnce()
    {
        var signal = new FetchQueueSignal();
        signal.Notify();

        var waited = await TimeAsync(() => signal.WaitAsync(Long, Ct));

        Assert.True(waited < TimeSpan.FromSeconds(5), $"Waited {waited}.");
    }

    [Fact]
    public async Task ManyNotifies_WakeTheWorkerOnce()
    {
        var signal = new FetchQueueSignal();
        signal.Notify();
        signal.Notify();
        await signal.WaitAsync(Long, Ct);

        var waited = await TimeAsync(() => signal.WaitAsync(TimeSpan.FromMilliseconds(300), Ct));

        Assert.True(waited >= TimeSpan.FromMilliseconds(250), $"Waited {waited}.");
    }

    [Fact]
    public async Task Wait_WithoutANotify_ReturnsAfterTheTimeout()
    {
        var waited = await TimeAsync(() => new FetchQueueSignal().WaitAsync(TimeSpan.FromMilliseconds(300), Ct));

        Assert.True(waited >= TimeSpan.FromMilliseconds(250), $"Waited {waited}.");
    }

    [Fact]
    public async Task Wait_WhenTheAppStops_Throws()
    {
        using var stopping = new CancellationTokenSource();
        var wait = new FetchQueueSignal().WaitAsync(Long, stopping.Token);

        await stopping.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => wait);
    }

    private static async Task<TimeSpan> TimeAsync(Func<Task> action)
    {
        var started = Stopwatch.GetTimestamp();
        await action();
        return Stopwatch.GetElapsedTime(started);
    }
}
