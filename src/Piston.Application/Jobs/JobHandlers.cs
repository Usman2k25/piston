using System.Globalization;
using System.Text.Json;
using Piston.Application.Common;
using Piston.Domain.Jobs;
using Piston.Domain.Records;

namespace Piston.Application.Jobs;

/// <summary>Payload of an IndexRecord job: which record of which car to turn into searchable text.</summary>
public sealed record IndexRecordPayload(Guid VehicleId, string RecordType, Guid RecordId);

/// <summary>Payload of the demo invoice job (Phase 5 stub). The first <see cref="FailFirstAttempts"/> attempts fail on purpose.</summary>
public sealed record DemoInvoicePayload(int FailFirstAttempts, int Seconds);

/// <summary>
/// Turns a fuel, service or expense record into one line of text ("12 Sep 2026, 78,200 km, Oil change at
/// ABC Motors: Engine oil 4L, Rs 8,500"). Phase 6 embeds that text for the AI's search (RAG); in Phase 5 the
/// job stores the text as its result so the pipeline can be seen working end to end.
/// The owner comes from the job, never from a signed-in user (the worker has none).
/// </summary>
public sealed class IndexRecordJobHandler(IVehicleRepository vehicles, IRecordRepository records) : IJobHandler
{
    private static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;

    public JobType Type => JobType.IndexRecord;

    public async Task<string> RunAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<IndexRecordPayload>(job.PayloadJson, JobScheduler.Json)
            ?? throw new InvalidOperationException("The job has no payload.");
        var vehicle = await vehicles.GetForOwnerAsync(payload.VehicleId, job.OwnerId, cancellationToken);

        string? text = vehicle is null ? null : payload.RecordType switch
        {
            nameof(FuelEntry) => await records.GetFuelAsync(payload.RecordId, cancellationToken) is { } f ? Describe(f) : null,
            nameof(ServiceRecord) => await records.GetServiceAsync(payload.RecordId, cancellationToken) is { } s ? Describe(s) : null,
            nameof(Expense) => await records.GetExpenseAsync(payload.RecordId, cancellationToken) is { } e ? Describe(e) : null,
            _ => throw new InvalidOperationException($"Records of type {payload.RecordType} are not indexed."),
        };

        // A record deleted before the worker got to it is not an error: there is nothing left to index.
        var result = text is null
            ? new { payload.RecordId, Indexed = false, Text = (string?)null, Note = "The record no longer exists." }
            : new { payload.RecordId, Indexed = false, Text = (string?)$"{vehicle!.DisplayName}: {text}", Note = "Text ready; embedding is added in Phase 6." };
        return JsonSerializer.Serialize(result, JobScheduler.Json);
    }

    public static string Describe(FuelEntry f) =>
        $"{Day(f.Date)}, {Km(f.OdometerKm.Value)}, fuel {f.Litres.ToString("0.##", Numbers)} L ({(f.IsFullTank ? "full tank" : "partial")})" +
        $"{(f.Station is null ? string.Empty : " at " + f.Station)}, {Rs(f.TotalPrice.Amount)}";

    public static string Describe(ServiceRecord s)
    {
        var parts = s.Items.Count == 0 ? string.Empty : ": " + string.Join(", ", s.Items.Select(i => i.PartName));
        var workshop = s.Workshop is null ? string.Empty : " at " + s.Workshop;
        return $"{Day(s.Date)}, {Km(s.OdometerKm.Value)}, {s.Type.ToString().ToLowerInvariant()} ({s.Category}) {s.Title}{workshop}{parts}, {Rs(s.TotalCost.Amount)}";
    }

    public static string Describe(Expense e) =>
        $"{Day(e.Date)}, expense {e.Category}{(e.Description is null ? string.Empty : " (" + e.Description + ")")}, {Rs(e.Amount.Amount)}";

    private static string Day(DateOnly d) => d.ToString("d MMM yyyy", Numbers);

    private static string Km(int km) => km.ToString("N0", Numbers) + " km";

    private static string Rs(decimal amount) => "Rs " + amount.ToString("N0", Numbers);
}

/// <summary>
/// Stand-in for the invoice reader that arrives in Phase 6. It waits a few seconds (so Queued →
/// Processing → Completed is visible on the dashboard) and can fail its first attempts on purpose to show
/// retries with backoff. It never creates records.
/// </summary>
public sealed class InvoiceExtractionStubHandler : IJobHandler
{
    public JobType Type => JobType.InvoiceExtraction;

    public async Task<string> RunAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<DemoInvoicePayload>(job.PayloadJson, JobScheduler.Json) ?? new DemoInvoicePayload(0, 2);
        await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(payload.Seconds, 0, 10)), cancellationToken);

        if (job.Attempts <= payload.FailFirstAttempts)
        {
            throw new InvalidOperationException($"Demo failure on attempt {job.Attempts} (asked to fail the first {payload.FailFirstAttempts}).");
        }

        return JsonSerializer.Serialize(new { Demo = true, job.Attempts, Message = "Invoice reading is a stub until Phase 6." }, JobScheduler.Json);
    }
}

// ---- Use cases the API exposes ----

public sealed record JobDto(
    Guid Id, JobType Type, JobStatus Status, int Attempts, string? Error, string? ResultJson, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    public static JobDto From(ProcessingJob j) => new(j.Id, j.Type, j.Status, j.Attempts, j.Error, j.ResultJson, j.CreatedAt, j.UpdatedAt);
}

public sealed record GetJobQuery(Guid JobId);

public sealed record ListJobsQuery(int Take = 20);

/// <param name="FailFirstAttempts">0 = succeed at once; 1–2 = show retries; 3 = fail for good.</param>
public sealed record QueueDemoJobCommand(int FailFirstAttempts, int Seconds = 3);

public sealed class GetJobHandler(ICurrentUser currentUser, IJobRepository jobs) : IQueryHandler<GetJobQuery, Result<JobDto>>
{
    public async Task<Result<JobDto>> HandleAsync(GetJobQuery q, CancellationToken cancellationToken = default) =>
        await jobs.GetForOwnerAsync(q.JobId, currentUser.UserId, cancellationToken) is { } job
            ? JobDto.From(job)
            : Error.NotFound("Job");
}

public sealed class ListJobsHandler(ICurrentUser currentUser, IJobRepository jobs) : IQueryHandler<ListJobsQuery, Result<IReadOnlyList<JobDto>>>
{
    public async Task<Result<IReadOnlyList<JobDto>>> HandleAsync(ListJobsQuery q, CancellationToken cancellationToken = default)
    {
        var list = await jobs.ListForOwnerAsync(currentUser.UserId, Math.Clamp(q.Take, 1, 100), cancellationToken);
        return Result<IReadOnlyList<JobDto>>.Success(list.Select(JobDto.From).ToList());
    }
}

/// <summary>Queues the invoice stub so the queue, retries and the live status chip can be demonstrated.</summary>
public sealed class QueueDemoJobHandler(ICurrentUser currentUser, JobScheduler scheduler, IUnitOfWork unitOfWork, IAuditLog audit)
    : ICommandHandler<QueueDemoJobCommand, Result<JobDto>>
{
    public async Task<Result<JobDto>> HandleAsync(QueueDemoJobCommand c, CancellationToken cancellationToken = default)
    {
        if (c.FailFirstAttempts is < 0 or > ProcessingJob.MaxAttempts || c.Seconds is < 0 or > 10)
        {
            return Error.Validation($"FailFirstAttempts must be 0–{ProcessingJob.MaxAttempts} and Seconds 0–10.");
        }

        var job = scheduler.Add(currentUser.UserId, JobType.InvoiceExtraction, new DemoInvoicePayload(c.FailFirstAttempts, c.Seconds));
        audit.Record(nameof(ProcessingJob), job.Id, "Queued");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await scheduler.StartAsync(job, cancellationToken);
        return JobDto.From(job);
    }
}
