using Piston.Domain.Common;

namespace Piston.Domain.Jobs;

public enum JobType
{
    InvoiceExtraction,
    IndexRecord,
    IndexKnowledgeDoc,
}

public enum JobStatus
{
    Queued,
    Processing,
    Completed,
    Failed,
}

/// <summary>
/// Background work saved in the database before it is queued, so a restart never loses it and a
/// failed job can be retried (up to <see cref="MaxAttempts"/>).
/// </summary>
public sealed class ProcessingJob : Entity, IOwned
{
    public const int MaxAttempts = 3;

    private ProcessingJob()
    {
        PayloadJson = null!;
    }

    public ProcessingJob(Guid ownerId, JobType type, string payloadJson)
    {
        OwnerId = Guard.NotEmpty(ownerId, "Owner");
        Type = type;
        PayloadJson = Guard.Required(payloadJson, "Payload", 100_000);
        Status = JobStatus.Queued;
    }

    public Guid OwnerId { get; private set; }

    public JobType Type { get; private set; }

    public JobStatus Status { get; private set; }

    public string PayloadJson { get; private set; }

    public string? ResultJson { get; private set; }

    public string? Error { get; private set; }

    public int Attempts { get; private set; }

    public bool CanRetry => Status == JobStatus.Failed && Attempts < MaxAttempts;

    public void Start(DateTimeOffset now)
    {
        if (Status is not (JobStatus.Queued or JobStatus.Failed))
        {
            throw new DomainException("invalid_job_state", $"A {Status} job cannot be started.");
        }

        Status = JobStatus.Processing;
        Attempts++;
        Error = null;
        Touch(now);
    }

    /// <summary>
    /// A job found "Processing" at start-up was interrupted by a restart (the worker died mid-way).
    /// It goes back to Queued; the attempt it used still counts.
    /// </summary>
    public void Requeue(DateTimeOffset now)
    {
        if (Status != JobStatus.Processing)
        {
            throw new DomainException("invalid_job_state", "Only an interrupted (processing) job can be requeued.");
        }

        Status = Attempts >= MaxAttempts ? JobStatus.Failed : JobStatus.Queued;
        Error = Status == JobStatus.Failed ? "Interrupted too many times." : null;
        Touch(now);
    }

    public void Complete(string resultJson, DateTimeOffset now)
    {
        EnsureProcessing();
        ResultJson = resultJson;
        Status = JobStatus.Completed;
        Touch(now);
    }

    /// <summary>
    /// Replaces the result of a finished job, e.g. an invoice draft the owner has now confirmed
    /// (so the same draft cannot be turned into records twice).
    /// </summary>
    public void UpdateResult(string resultJson, DateTimeOffset now)
    {
        if (Status != JobStatus.Completed)
        {
            throw new DomainException("invalid_job_state", "Only a completed job has a result to update.");
        }

        ResultJson = resultJson;
        Touch(now);
    }

    public void Fail(string error, DateTimeOffset now)
    {
        EnsureProcessing();
        Error = error.Length > 2000 ? error[..2000] : error;
        Status = JobStatus.Failed;
        Touch(now);
    }

    private void EnsureProcessing()
    {
        if (Status != JobStatus.Processing)
        {
            throw new DomainException("invalid_job_state", "Only a processing job can finish.");
        }
    }
}
