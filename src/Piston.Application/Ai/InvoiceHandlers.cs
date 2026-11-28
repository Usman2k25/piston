using System.Text.Json;
using FluentValidation;
using Piston.Application.Common;
using Piston.Application.Documents;
using Piston.Application.Jobs;
using Piston.Application.Records;
using Piston.Domain.Documents;
using Piston.Domain.Jobs;
using Piston.Domain.Knowledge;
using Piston.Domain.Records;

namespace Piston.Application.Ai;

/// <summary>
/// Payload of an InvoiceExtraction job. With a <see cref="DocumentId"/> it reads that invoice; without one it
/// is the Phase 5 demo (waits <see cref="Seconds"/>, fails the first <see cref="FailFirstAttempts"/> attempts).
/// </summary>
public sealed record InvoiceJobPayload(Guid? VehicleId, Guid? DocumentId, int FailFirstAttempts = 0, int Seconds = 0);

/// <summary>What a finished invoice job stores (ProcessingJobs.ResultJson). Confirmed ids are set once, by the owner.</summary>
public sealed record InvoiceJobResult(
    Guid VehicleId,
    Guid DocumentId,
    string FileName,
    InvoiceDraft Draft,
    string TextPreview,
    bool AiUsed,
    string? Notice,
    Guid? ConfirmedServiceId = null,
    IReadOnlyList<Guid>? ConfirmedExpenseIds = null,
    DateTimeOffset? ConfirmedAt = null)
{
    public bool IsConfirmed => ConfirmedServiceId is not null;
}

/// <summary>
/// The invoice reader (background job): file from storage → text (PdfPig for PDFs, the vision model for
/// photos) → the chat model fills a JSON schema → <see cref="InvoiceDraftBuilder"/> checks it in C# → a draft
/// stored as the job result. The invoice text is also indexed so the chat can cite it. No record is created here.
/// </summary>
public sealed class InvoiceExtractionJobHandler(
    IDocumentRepository documents,
    IVehicleRepository vehicles,
    IFileStorage storage,
    IEnumerable<IDocumentTextExtractor> extractors,
    IAiChatService ai,
    KnowledgeIndexer indexer,
    IClock clock) : IJobHandler
{
    public const int MaxTextForModel = 12_000;

    public JobType Type => JobType.InvoiceExtraction;

    public async Task<string> RunAsync(ProcessingJob job, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<InvoiceJobPayload>(job.PayloadJson, JobScheduler.Json) ?? new InvoiceJobPayload(null, null);
        if (payload.DocumentId is not { } documentId || payload.VehicleId is not { } vehicleId)
        {
            return await DemoAsync(job, payload, cancellationToken);
        }

        var document = await documents.GetForOwnerAsync(documentId, job.OwnerId, cancellationToken)
            ?? throw new InvalidOperationException("The invoice file was deleted before it could be read.");
        var vehicle = await vehicles.GetForOwnerAsync(vehicleId, job.OwnerId, cancellationToken)
            ?? throw new InvalidOperationException("The car no longer exists.");
        var lastAttempt = job.Attempts >= ProcessingJob.MaxAttempts;

        // 1. Text out of the file.
        var bytes = await storage.DownloadAsync(document.StorageKey, cancellationToken);
        var extractor = extractors.FirstOrDefault(e => e.CanRead(document.ContentType))
            ?? throw new InvalidOperationException($"Files of type {document.ContentType} cannot be read.");
        IReadOnlyList<string> pages = [];
        string? notice = null;
        try
        {
            pages = await extractor.ExtractAsync(bytes, document.ContentType, cancellationToken);
        }
        catch (AiUnavailableException ex) when (lastAttempt || !ai.IsEnabled)
        {
            notice = ex.Message; // a photo needs the vision model; the owner fills the draft in by hand
        }

        var text = TextChunker.Normalise(string.Join("\n\n", pages));

        // 2. Draft from the text (AI), checked in C#. Failures are retried; the last attempt falls back to an empty draft.
        InvoiceDraft draft;
        var aiUsed = false;
        if (text.Length == 0)
        {
            draft = InvoiceDraftBuilder.Empty(notice is null
                ? "No text could be read from this file (a scanned PDF needs a photo upload instead). Fill in the details yourself."
                : "The photo could not be read. Fill in the details yourself.");
        }
        else if (!ai.IsEnabled)
        {
            notice = "AI reading is switched off.";
            draft = InvoiceDraftBuilder.Empty("AI reading is switched off: fill in the details from the text below.");
        }
        else
        {
            try
            {
                var json = await ai.CompleteAsync(
                    new AiChatRequest(AiPrompts.InvoiceExtraction,
                        [new AiChatTurn(AiChatRole.User, "INVOICE TEXT:\n" + (text.Length > MaxTextForModel ? text[..MaxTextForModel] : text))],
                        JsonOutput: true, MaxTokens: 2000),
                    cancellationToken);
                draft = InvoiceDraftBuilder.FromModelJson(json, vehicle.CurrentOdometerKm.Value, clock.Today);
                aiUsed = true;
            }
            catch (Exception ex) when (ex is AiUnavailableException or JsonException && lastAttempt)
            {
                notice = ex is JsonException ? "The AI's answer could not be understood." : ex.Message;
                draft = InvoiceDraftBuilder.Empty($"{notice} Fill in the details from the text below.");
            }
        }

        // 3. Make the invoice searchable for the chat ("cites invoice"). Done last, so a failed attempt adds nothing.
        await indexer.RemoveSourceAsync(job.OwnerId, document.Id, cancellationToken);
        if (text.Length > 0)
        {
            var knowledge = new KnowledgeDocument($"Invoice {document.FileName}", KnowledgeScope.Owner, KnowledgeSourceType.Invoice,
                job.OwnerId, vehicle.Id, sourceId: document.Id);
            await indexer.AddAsync(knowledge, TextChunker.Split([text]), cancellationToken);
        }

        var result = new InvoiceJobResult(vehicle.Id, document.Id, document.FileName, draft,
            text.Length > 3000 ? text[..3000] + "…" : text, aiUsed, notice, null, []);
        return JsonSerializer.Serialize(result, JobScheduler.Json);
    }

    /// <summary>The Phase 5 demo of the queue: waits, and fails the first attempts on purpose. Creates nothing.</summary>
    private static async Task<string> DemoAsync(ProcessingJob job, InvoiceJobPayload payload, CancellationToken cancellationToken)
    {
        await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(payload.Seconds, 0, 10)), cancellationToken);
        if (job.Attempts <= payload.FailFirstAttempts)
        {
            throw new InvalidOperationException($"Demo failure on attempt {job.Attempts} (asked to fail the first {payload.FailFirstAttempts}).");
        }

        return JsonSerializer.Serialize(new { Demo = true, job.Attempts, Message = "Demo job: the queue works. Upload an invoice on the AI page to read a real one." }, JobScheduler.Json);
    }
}

// ---- Use cases ----

/// <summary>Upload an invoice (PDF or photo) for a car and queue the reader. Answers at once with the job.</summary>
public sealed record QueueInvoiceCommand(Guid VehicleId, string FileName, string ContentType, long SizeBytes, Stream Content);

public sealed record QueuedInvoiceDto(JobDto Job, DocumentDto Document);

public sealed record GetInvoiceDraftQuery(Guid JobId);

/// <param name="Result">Null until the job has completed.</param>
public sealed record InvoiceDraftStatusDto(JobDto Job, InvoiceJobResult? Result);

public sealed record InvoiceExpenseInput(DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description);

/// <summary>The (possibly edited) draft the owner accepts. Becomes a real service record (+ optional expenses).</summary>
public sealed record ConfirmInvoiceCommand(
    Guid JobId,
    DateOnly Date,
    int OdometerKm,
    ServiceType Type,
    ServiceCategory Category,
    string Title,
    string? Workshop,
    string? Description,
    decimal LabourCost,
    IReadOnlyList<ServiceItemInput> Items,
    IReadOnlyList<InvoiceExpenseInput> Expenses);

public sealed record ConfirmedInvoiceDto(ServiceRecordDto Service, IReadOnlyList<ExpenseDto> Expenses);

public sealed class QueueInvoiceHandler(
    ICommandHandler<UploadDocumentCommand, Result<DocumentDto>> upload,
    ICurrentUser currentUser,
    JobScheduler scheduler,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<QueueInvoiceCommand, Result<QueuedInvoiceDto>>
{
    public async Task<Result<QueuedInvoiceDto>> HandleAsync(QueueInvoiceCommand c, CancellationToken cancellationToken = default)
    {
        // Same checks as any document: owner's car, not sold, PDF/photo under 10 MB.
        var uploaded = await upload.HandleAsync(
            new UploadDocumentCommand(c.VehicleId, c.FileName, c.ContentType, c.SizeBytes, c.Content, DocumentType.Invoice, null, null), cancellationToken);
        if (uploaded.IsFailure)
        {
            return uploaded.Error!;
        }

        var document = uploaded.Value;
        var job = scheduler.Add(currentUser.UserId, JobType.InvoiceExtraction, new InvoiceJobPayload(c.VehicleId, document.Id));
        audit.Record(nameof(ProcessingJob), job.Id, "InvoiceQueued", c.VehicleId);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await scheduler.StartAsync(job, cancellationToken);
        return new QueuedInvoiceDto(JobDto.From(job), document);
    }
}

public sealed class GetInvoiceDraftHandler(ICurrentUser currentUser, IJobRepository jobs)
    : IQueryHandler<GetInvoiceDraftQuery, Result<InvoiceDraftStatusDto>>
{
    public async Task<Result<InvoiceDraftStatusDto>> HandleAsync(GetInvoiceDraftQuery q, CancellationToken cancellationToken = default)
    {
        var job = await jobs.GetForOwnerAsync(q.JobId, currentUser.UserId, cancellationToken);
        if (job is not { Type: JobType.InvoiceExtraction })
        {
            return Error.NotFound("Invoice job");
        }

        return new InvoiceDraftStatusDto(JobDto.From(job), InvoiceResults.Read(job));
    }
}

/// <summary>
/// Owner accepts the draft: everything is validated first (so nothing is half-created), then the service record
/// (and expenses) are added through the normal handlers (ownership, sold-car rule, odometer, audit, index job),
/// the invoice file is attached to the new service, and the job remembers it was confirmed.
/// </summary>
public sealed class ConfirmInvoiceHandler(
    ICurrentUser currentUser,
    IJobRepository jobs,
    IDocumentRepository documents,
    IValidator<AddServiceRecordCommand> serviceValidator,
    IValidator<AddExpenseCommand> expenseValidator,
    ICommandHandler<AddServiceRecordCommand, Result<ServiceRecordDto>> addService,
    ICommandHandler<AddExpenseCommand, Result<ExpenseDto>> addExpense,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<ConfirmInvoiceCommand, Result<ConfirmedInvoiceDto>>
{
    public async Task<Result<ConfirmedInvoiceDto>> HandleAsync(ConfirmInvoiceCommand c, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var job = await jobs.GetAsync(c.JobId, cancellationToken);
        if (job is null || job.OwnerId != owner || job.Type != JobType.InvoiceExtraction)
        {
            return Error.NotFound("Invoice job");
        }

        if (job.Status != JobStatus.Completed || InvoiceResults.Read(job) is not { } result)
        {
            return Error.Conflict("draft_not_ready", "The invoice has not been read yet.");
        }

        if (result.IsConfirmed)
        {
            return Error.Conflict("already_confirmed", "This invoice has already been saved as a record.");
        }

        var service = new AddServiceRecordCommand(result.VehicleId, c.Date, c.OdometerKm, c.Type, c.Category, c.Title,
            c.Description, c.Workshop, c.LabourCost, c.Items ?? []);
        var expenses = (c.Expenses ?? []).Select(e => new AddExpenseCommand(result.VehicleId, e.Date, e.Category, e.Amount, e.Description)).ToList();
        if (await serviceValidator.ValidateToErrorAsync(service, cancellationToken) is { } invalid)
        {
            return invalid;
        }

        foreach (var e in expenses)
        {
            if (await expenseValidator.ValidateToErrorAsync(e, cancellationToken) is { } invalidExpense)
            {
                return invalidExpense;
            }
        }

        var saved = await addService.HandleAsync(service, cancellationToken);
        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        var savedExpenses = new List<ExpenseDto>();
        foreach (var e in expenses)
        {
            var r = await addExpense.HandleAsync(e, cancellationToken);
            if (r.IsSuccess)
            {
                savedExpenses.Add(r.Value);
            }
        }

        var now = clock.UtcNow;
        if (await documents.GetForOwnerAsync(result.DocumentId, owner, cancellationToken) is { } file)
        {
            file.LinkTo(LinkedRecordType.Service, saved.Value.Id, now); // the service is now "document supported"
        }

        job.UpdateResult(JsonSerializer.Serialize(
            result with { ConfirmedServiceId = saved.Value.Id, ConfirmedExpenseIds = savedExpenses.Select(e => e.Id).ToList(), ConfirmedAt = now },
            JobScheduler.Json), now);
        audit.Record(nameof(ProcessingJob), job.Id, "InvoiceConfirmed", result.VehicleId);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return new ConfirmedInvoiceDto(saved.Value with { DocumentCount = saved.Value.DocumentCount + 1 }, savedExpenses);
    }
}

internal static class InvoiceResults
{
    /// <summary>The draft of a completed invoice job, or null (still running, failed, or a demo job).</summary>
    public static InvoiceJobResult? Read(ProcessingJob job)
    {
        if (job.Status != JobStatus.Completed || string.IsNullOrWhiteSpace(job.ResultJson))
        {
            return null;
        }

        try
        {
            var result = JsonSerializer.Deserialize<InvoiceJobResult>(job.ResultJson, JobScheduler.Json);
            return result is { DocumentId: var d, Draft: not null } && d != Guid.Empty ? result : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
