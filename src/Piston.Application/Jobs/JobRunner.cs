using System.Text.Json;
using Piston.Application.Common;
using Piston.Domain.Jobs;

namespace Piston.Application.Jobs;

/// <summary>
/// Puts a job on the queue in two steps, so a job is never on the queue without being in the database:
/// <see cref="Add"/> before the handler's single SaveChanges, <see cref="StartAsync"/> after it.
/// </summary>
public sealed class JobScheduler(IJobRepository jobs, IJobQueue queue, INotificationPublisher notifications)
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public ProcessingJob Add(Guid ownerId, JobType type, object payload)
    {
        var job = new ProcessingJob(ownerId, type, JsonSerializer.Serialize(payload, Json));
        jobs.Add(job);
        return job;
    }

    /// <summary>Call after the job row is saved: wakes the worker and tells the owner's screens "Queued".</summary>
    public async Task StartAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        await queue.EnqueueAsync(job.Id, TimeSpan.Zero, cancellationToken);
        await notifications.JobChangedAsync(job.OwnerId, JobNotification.From(job), cancellationToken);
    }
}

public enum JobRunOutcome
{
    /// <summary>Nothing to do: unknown id, already finished, or already running.</summary>
    Skipped,
    Completed,

    /// <summary>Failed, attempts left: enqueue again after <see cref="JobRunner.Backoff"/>.</summary>
    WillRetry,

    /// <summary>Failed for the last time.</summary>
    Failed,
}

/// <summary>
/// Runs one job: Queued → Processing (saved and pushed to the owner) → the matching
/// <see cref="IJobHandler"/> → Completed or Failed (saved and pushed). The worker creates a new DI scope per
/// run, so each attempt has its own DbContext.
/// </summary>
public sealed class JobRunner(
    IJobRepository jobs,
    IEnumerable<IJobHandler> handlers,
    IUnitOfWork unitOfWork,
    INotificationPublisher notifications,
    IClock clock)
{
    /// <summary>Wait before the next attempt: 2 s after the first failure, 4 s after the second (2^attempts).</summary>
    public static TimeSpan Backoff(int attempts) => TimeSpan.FromSeconds(Math.Pow(2, Math.Clamp(attempts, 1, 6)));

    public async Task<JobRunOutcome> RunAsync(Guid jobId, CancellationToken cancellationToken)
    {
        var job = await jobs.GetAsync(jobId, cancellationToken);
        if (job is null || job.Status is JobStatus.Completed or JobStatus.Processing || job is { Status: JobStatus.Failed, CanRetry: false })
        {
            return JobRunOutcome.Skipped;
        }

        job.Start(clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await notifications.JobChangedAsync(job.OwnerId, JobNotification.From(job), cancellationToken);

        try
        {
            var handler = handlers.FirstOrDefault(h => h.Type == job.Type)
                ?? throw new InvalidOperationException($"No handler for {job.Type} jobs.");
            var result = await handler.RunAsync(job, cancellationToken);
            job.Complete(result, clock.UtcNow);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            job.Fail(ex.Message, clock.UtcNow);
        }

        // Not the request's token: the outcome must be saved even while the app is shutting down.
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        await notifications.JobChangedAsync(job.OwnerId, JobNotification.From(job), CancellationToken.None);

        return job.Status == JobStatus.Completed ? JobRunOutcome.Completed
            : job.CanRetry ? JobRunOutcome.WillRetry
            : JobRunOutcome.Failed;
    }

    /// <summary>
    /// At start-up: jobs left "Processing" by a crash go back to Queued, then every unfinished job id is
    /// returned so the worker can put it on the in-memory queue again.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> RecoverAsync(CancellationToken cancellationToken)
    {
        var unfinished = await jobs.ListUnfinishedAsync(cancellationToken);
        foreach (var job in unfinished.Where(j => j.Status == JobStatus.Processing))
        {
            job.Requeue(clock.UtcNow);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return unfinished.Where(j => j.Status == JobStatus.Queued || j.CanRetry).Select(j => j.Id).ToList();
    }
}
