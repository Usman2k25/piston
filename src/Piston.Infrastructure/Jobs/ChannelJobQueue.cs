using System.Threading.Channels;
using Piston.Application.Jobs;

namespace Piston.Infrastructure.Jobs;

/// <summary>
/// The in-memory queue: a System.Threading.Channels channel of job ids, written by request handlers and
/// read by the single JobWorker. Unbounded because each item is only a Guid and the durable copy of every
/// job is its ProcessingJobs row. A delayed enqueue (retry backoff) waits on a timer, then writes.
/// Registered as a singleton: every request and the worker share this one channel.
/// </summary>
public sealed class ChannelJobQueue(TimeProvider time) : IJobQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions { SingleReader = true });

    public ValueTask EnqueueAsync(Guid jobId, TimeSpan delay = default, CancellationToken cancellationToken = default)
    {
        if (delay <= TimeSpan.Zero)
        {
            return _channel.Writer.WriteAsync(jobId, CancellationToken.None);
        }

        // Not tied to the caller's token: the retry must happen even after the request that caused it ended.
        _ = Task.Delay(delay, time).ContinueWith(_ => _channel.Writer.TryWrite(jobId), TaskScheduler.Default);
        return ValueTask.CompletedTask;
    }

    /// <summary>The worker's side: job ids in arrival order, until shutdown.</summary>
    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
}
