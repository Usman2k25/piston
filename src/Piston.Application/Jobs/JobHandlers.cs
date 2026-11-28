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
/// ABC Motors: Engine oil 4L, Rs 8,500"), embeds it and stores it as the owner's knowledge for the AI's
/// search (RAG), tagged with the owner and car. An edited record replaces its old chunk; a deleted record
/// (the job finds nothing) removes it. The owner comes from the job, never from a signed-in user.
/// </summary>
public sealed class IndexRecordJobHandler(IVehicleRepository vehicles, IRecordRepository records, Ai.KnowledgeIndexer indexer) : IJobHandler
{
    private static readonly CultureInfo Numbers = CultureInfo.InvariantCulture;

    public JobType Type => JobType.IndexRecord;

    public async Task<string> RunAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<IndexRecordPayload>(job.PayloadJson, JobScheduler.Json)
            ?? throw new InvalidOperationException("The job has no payload.");
        var vehicle = await vehicles.GetForOwnerAsync(payload.VehicleId, job.OwnerId, cancellationToken);

        (string Title, string Text)? entry = vehicle is null ? null : payload.RecordType switch
        {
            nameof(FuelEntry) => await records.GetFuelAsync(payload.RecordId, cancellationToken) is { } f
                ? ($"Fuel {Day(f.Date)}", Describe(f)) : null,
            nameof(ServiceRecord) => await records.GetServiceAsync(payload.RecordId, cancellationToken) is { } s
                ? ($"Service {Day(s.Date)}: {s.Title}", Describe(s) + (s.Description is null ? string.Empty : ". Notes: " + s.Description)) : null,
            nameof(Expense) => await records.GetExpenseAsync(payload.RecordId, cancellationToken) is { } e
                ? ($"Expense {Day(e.Date)}: {e.Category}", Describe(e)) : null,
            _ => throw new InvalidOperationException($"Records of type {payload.RecordType} are not indexed."),
        };

        var replaced = await indexer.RemoveSourceAsync(job.OwnerId, payload.RecordId, cancellationToken);
        if (entry is not { } e2)
        {
            // Deleted (or its car is gone): nothing to index, and the old chunk (if any) is removed.
            return JsonSerializer.Serialize(new { payload.RecordId, Indexed = false, Removed = replaced, Note = "The record no longer exists." }, JobScheduler.Json);
        }

        var text = $"{vehicle!.DisplayName}: {e2.Text}";
        var document = new Domain.Knowledge.KnowledgeDocument(
            e2.Title, Domain.Knowledge.KnowledgeScope.Owner, Domain.Knowledge.KnowledgeSourceType.Record, job.OwnerId, vehicle.Id, sourceId: payload.RecordId);
        await indexer.AddAsync(document, [new Ai.TextChunk(0, text, null)], cancellationToken);
        return JsonSerializer.Serialize(new { payload.RecordId, Indexed = true, Replaced = replaced, Text = text }, JobScheduler.Json);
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
