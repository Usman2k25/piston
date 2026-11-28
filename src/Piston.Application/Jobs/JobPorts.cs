using Piston.Domain.Jobs;

namespace Piston.Application.Jobs;

/// <summary>Rows of the ProcessingJobs table: the durable half of the queue.</summary>
public interface IJobRepository
{
    /// <summary>Any owner's job, tracked. Only the background worker uses this (it has no signed-in user).</summary>
    Task<ProcessingJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task<ProcessingJob?> GetForOwnerAsync(Guid jobId, Guid ownerId, CancellationToken cancellationToken = default);

    /// <summary>The owner's latest jobs, newest first.</summary>
    Task<IReadOnlyList<ProcessingJob>> ListForOwnerAsync(Guid ownerId, int take, CancellationToken cancellationToken = default);

    /// <summary>Tracked jobs that still have work to do: Queued, Processing (interrupted) or Failed with attempts left.</summary>
    Task<IReadOnlyList<ProcessingJob>> ListUnfinishedAsync(CancellationToken cancellationToken = default);

    void Add(ProcessingJob job);
}

/// <summary>
/// The fast, in-memory half of the queue: it only carries job ids to the worker. Losing it (restart) is
/// harmless because every job is saved first and the worker re-enqueues unfinished jobs at start-up.
/// </summary>
public interface IJobQueue
{
    /// <param name="delay">Wait this long before the worker sees the job (retry backoff). Zero = now.</param>
    ValueTask EnqueueAsync(Guid jobId, TimeSpan delay = default, CancellationToken cancellationToken = default);
}

/// <summary>
/// Does the work of one job type and returns the result as JSON. Throwing = this attempt failed (the
/// runner retries up to <see cref="ProcessingJob.MaxAttempts"/>). New job types are new classes (Open/Closed).
/// </summary>
public interface IJobHandler
{
    JobType Type { get; }

    Task<string> RunAsync(ProcessingJob job, CancellationToken cancellationToken);
}
