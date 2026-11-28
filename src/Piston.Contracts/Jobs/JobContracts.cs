namespace Piston.Contracts.Jobs;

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

/// <summary>A background job. <see cref="ResultJson"/> is set once Completed, <see cref="Error"/> after a failed attempt.</summary>
public sealed record JobResponse(
    Guid Id, JobType Type, JobStatus Status, int Attempts, string? Error, string? ResultJson, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <param name="FailFirstAttempts">0 = succeed; 1–2 = succeed after retries; 3 = fail for good.</param>
/// <param name="Seconds">How long each attempt "works" (0–10).</param>
public sealed record DemoJobRequest(int FailFirstAttempts = 0, int Seconds = 3);
