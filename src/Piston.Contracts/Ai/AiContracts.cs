using Piston.Contracts.Dashboard;
using Piston.Contracts.Documents;
using Piston.Contracts.Jobs;
using Piston.Contracts.Records;

namespace Piston.Contracts.Ai;

// Copies of the Domain enums (same names; they travel as text).

public enum KnowledgeScope
{
    Global,
    Owner,
}

public enum KnowledgeSourceType
{
    Manual,
    Guide,
    Invoice,
    Record,
}

public enum AiMessageRole
{
    User,
    Assistant,
}

public enum InsightSeverity
{
    Info,
    Warning,
    Alert,
}

// ---- Chat ----

/// <param name="ConversationId">Continue a conversation; null starts a new one.</param>
/// <param name="VehicleId">Ask about one car; null = all cars.</param>
public sealed record AskAiRequest(string Question, Guid? ConversationId = null, Guid? VehicleId = null);

/// <summary>A source chip. <see cref="Ref"/> is the tag cited in the answer ("S2", "G1", "P").</summary>
public sealed record AiSourceResponse(
    string Ref, string Title, KnowledgeScope Scope, KnowledgeSourceType SourceType, Guid? SourceId, Guid? VehicleId, string Snippet, int? PageNumber);

/// <param name="AiUsed">False = the AI was off or failed and <see cref="Answer"/> lists the matching sources instead.</param>
/// <param name="ToolsUsed">C# functions the model called for exact numbers (e.g. GetLastService).</param>
public sealed record AiAnswerResponse(
    Guid ConversationId, string Answer, IReadOnlyList<AiSourceResponse> Sources, IReadOnlyList<string> ToolsUsed, bool AiUsed, string? Notice, DateTimeOffset At);

public sealed record AiConversationSummaryResponse(Guid Id, Guid? VehicleId, string Title, DateTimeOffset UpdatedAt);

public sealed record AiMessageResponse(Guid Id, AiMessageRole Role, string Content, IReadOnlyList<AiSourceResponse> Sources, DateTimeOffset CreatedAt);

public sealed record AiConversationResponse(Guid Id, Guid? VehicleId, string Title, IReadOnlyList<AiMessageResponse> Messages);

/// <param name="SearchMode">"vector" (embedding model loaded) or "keyword" (full-text fallback).</param>
public sealed record AiStatusResponse(bool ChatEnabled, bool EmbeddingsAvailable, string SearchMode);

public sealed record ReindexResponse(int JobsQueued);

// ---- Insights ----

public sealed record InsightResponse(string Code, InsightSeverity Severity, string Title, string Detail);

/// <param name="Facts">Calculated in C#; always present.</param>
/// <param name="Explanation">The AI's wording of the facts (only when asked and available).</param>
public sealed record VehicleInsightsResponse(IReadOnlyList<InsightResponse> Facts, string? Explanation, bool AiUsed, string? Notice, DateTimeOffset GeneratedAt);

// ---- Maintenance planner ----

/// <param name="State">Null for a suggestion that is not confirmed yet.</param>
public sealed record MaintenancePlanItemResponse(
    Guid ScheduleId,
    ServiceCategory Category,
    string Title,
    int? IntervalKm,
    int? IntervalMonths,
    bool IsConfirmed,
    MaintenanceState? State,
    int? DueAtKm,
    DateOnly? DueOn,
    int? KmLeft,
    int? DaysLeft,
    DateOnly? LastServiceDate,
    int? LastServiceKm,
    string? LastServiceTitle);

public sealed record MaintenancePlanResponse(
    Guid VehicleId, int CurrentOdometerKm, IReadOnlyList<MaintenancePlanItemResponse> Items, string? Explanation, bool AiUsed, string? Notice);

public sealed record AddScheduleRequest(ServiceCategory Category, string Title, int? IntervalKm, int? IntervalMonths);

public sealed record ConfirmScheduleRequest(int? IntervalKm, int? IntervalMonths);

// ---- Resale readiness ----

public sealed record ReadinessCheckResponse(string Code, bool Passed, string Title, string Detail);

public sealed record ResaleReadinessResponse(int Score, IReadOnlyList<ReadinessCheckResponse> Checks, string? ListingDraft, bool AiUsed, string? Notice);

// ---- Invoice reader ----

public sealed record InvoiceLineResponse(string PartName, string? Brand, decimal Quantity, decimal UnitCost);

public sealed record InvoiceDraftResponse(
    DateOnly? Date,
    string? Workshop,
    int? OdometerKm,
    string Title,
    ServiceType Type,
    ServiceCategory Category,
    decimal LabourCost,
    IReadOnlyList<InvoiceLineResponse> Items,
    decimal? InvoiceTotal,
    decimal CalculatedTotal,
    string? Notes,
    IReadOnlyList<string> Warnings);

public sealed record InvoiceResultResponse(
    Guid VehicleId,
    Guid DocumentId,
    string FileName,
    InvoiceDraftResponse Draft,
    string TextPreview,
    bool AiUsed,
    string? Notice,
    Guid? ConfirmedServiceId,
    IReadOnlyList<Guid> ConfirmedExpenseIds,
    DateTimeOffset? ConfirmedAt);

/// <param name="Result">Null until the job has completed.</param>
public sealed record InvoiceStatusResponse(JobResponse Job, InvoiceResultResponse? Result);

public sealed record QueuedInvoiceResponse(JobResponse Job, DocumentResponse Document);

public sealed record InvoiceExpenseRequest(DateOnly Date, ExpenseCategory Category, decimal Amount, string? Description);

/// <summary>The draft as the owner accepts it (edited or not).</summary>
public sealed record ConfirmInvoiceRequest(
    DateOnly Date,
    int OdometerKm,
    ServiceType Type,
    ServiceCategory Category,
    string Title,
    string? Workshop,
    string? Description,
    decimal LabourCost,
    IReadOnlyList<ServiceItemRequest> Items,
    IReadOnlyList<InvoiceExpenseRequest>? Expenses = null);

public sealed record ConfirmedInvoiceResponse(ServiceRecordResponse Service, IReadOnlyList<ExpenseResponse> Expenses);

// ---- Buyer assistant (public) ----

public sealed record AskPassportRequest(string Question);

public sealed record PassportAnswerResponse(string Answer, IReadOnlyList<AiSourceResponse> Sources, bool AiUsed, string? Notice);

// ---- Admin knowledge ----

public sealed record KnowledgeDocumentResponse(Guid Id, string Title, string? Make, string? Model, KnowledgeSourceType SourceType, int Chunks, DateTimeOffset CreatedAt);

public sealed record QueuedKnowledgeResponse(KnowledgeDocumentResponse Document, JobResponse Job);
