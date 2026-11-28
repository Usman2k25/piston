using Piston.Application.Ai;
using Piston.Application.Records;
using Piston.Contracts.Ai;
using Piston.Contracts.Dashboard;
using Piston.Contracts.Records;
using DA = Piston.Domain.Ai;
using DI = Piston.Domain.Insights;
using DK = Piston.Domain.Knowledge;
using DM = Piston.Domain.Maintenance;
using DR = Piston.Domain.Records;

namespace Piston.Api.Http;

public static partial class ContractMapping
{
    // ---- Chat ----
    public static AiSourceResponse ToResponse(this AiSourceDto s) => new(
        s.Ref, s.Title, MapEnum<DK.KnowledgeScope, KnowledgeScope>(s.Scope), MapEnum<DK.KnowledgeSourceType, KnowledgeSourceType>(s.SourceType),
        s.SourceId, s.VehicleId, s.Snippet, s.PageNumber);

    public static AiAnswerResponse ToResponse(this AiAnswerDto a) =>
        new(a.ConversationId, a.Answer, a.Sources.Select(s => s.ToResponse()).ToList(), a.ToolsUsed, a.AiUsed, a.Notice, a.At);

    public static AiConversationSummaryResponse ToResponse(this AiConversationSummaryDto c) => new(c.Id, c.VehicleId, c.Title, c.UpdatedAt);

    public static AiConversationResponse ToResponse(this AiConversationDto c) => new(c.Id, c.VehicleId, c.Title, c.Messages
        .Select(m => new AiMessageResponse(m.Id, MapEnum<DA.AiMessageRole, AiMessageRole>(m.Role), m.Content, m.Sources.Select(s => s.ToResponse()).ToList(), m.CreatedAt))
        .ToList());

    public static AiStatusResponse ToResponse(this AiStatusDto s) => new(s.ChatEnabled, s.EmbeddingsAvailable, s.SearchMode);

    // ---- Insights, planner, resale ----
    public static VehicleInsightsResponse ToResponse(this VehicleInsightsDto i) => new(
        i.Facts.Select(f => new InsightResponse(f.Code, MapEnum<DI.InsightSeverity, InsightSeverity>(f.Severity), f.Title, f.Detail)).ToList(),
        i.Explanation, i.AiUsed, i.Notice, i.GeneratedAt);

    public static MaintenancePlanResponse ToResponse(this MaintenancePlanDto p) => new(
        p.VehicleId,
        p.CurrentOdometerKm,
        p.Items.Select(i => new MaintenancePlanItemResponse(
            i.ScheduleId, MapEnum<DR.ServiceCategory, ServiceCategory>(i.Category), i.Title, i.IntervalKm, i.IntervalMonths, i.IsConfirmed,
            i.State is { } s ? MapEnum<DM.MaintenanceState, MaintenanceState>(s) : null,
            i.DueAtKm, i.DueOn, i.KmLeft, i.DaysLeft, i.LastServiceDate, i.LastServiceKm, i.LastServiceTitle)).ToList(),
        p.Explanation, p.AiUsed, p.Notice);

    public static AddScheduleCommand ToCommand(this AddScheduleRequest r, Guid vehicleId) =>
        new(vehicleId, MapEnum<ServiceCategory, DR.ServiceCategory>(r.Category), r.Title, r.IntervalKm, r.IntervalMonths);

    public static ResaleReadinessResponse ToResponse(this ResaleReadinessDto r) => new(
        r.Score, r.Checks.Select(c => new ReadinessCheckResponse(c.Code, c.Passed, c.Title, c.Detail)).ToList(), r.ListingDraft, r.AiUsed, r.Notice);

    // ---- Invoices ----
    public static InvoiceResultResponse ToResponse(this InvoiceJobResult r) => new(
        r.VehicleId,
        r.DocumentId,
        r.FileName,
        new InvoiceDraftResponse(
            r.Draft.Date, r.Draft.Workshop, r.Draft.OdometerKm, r.Draft.Title,
            MapEnum<DR.ServiceType, ServiceType>(r.Draft.Type), MapEnum<DR.ServiceCategory, ServiceCategory>(r.Draft.Category),
            r.Draft.LabourCost,
            r.Draft.Items.Select(i => new InvoiceLineResponse(i.PartName, i.Brand, i.Quantity, i.UnitCost)).ToList(),
            r.Draft.InvoiceTotal, r.Draft.CalculatedTotal, r.Draft.Notes, r.Draft.Warnings),
        r.TextPreview,
        r.AiUsed,
        r.Notice,
        r.ConfirmedServiceId,
        r.ConfirmedExpenseIds ?? [],
        r.ConfirmedAt);

    public static InvoiceStatusResponse ToResponse(this InvoiceDraftStatusDto s) => new(s.Job.ToResponse(), s.Result?.ToResponse());

    public static QueuedInvoiceResponse ToResponse(this QueuedInvoiceDto q) => new(q.Job.ToResponse(), q.Document.ToResponse());

    public static ConfirmInvoiceCommand ToCommand(this ConfirmInvoiceRequest r, Guid jobId) => new(
        jobId,
        r.Date,
        r.OdometerKm,
        MapEnum<ServiceType, DR.ServiceType>(r.Type),
        MapEnum<ServiceCategory, DR.ServiceCategory>(r.Category),
        r.Title,
        r.Workshop,
        r.Description,
        r.LabourCost,
        (r.Items ?? []).Select(i => new ServiceItemInput(i.PartName, i.Brand, i.Quantity, i.UnitCost)).ToList(),
        (r.Expenses ?? []).Select(e => new InvoiceExpenseInput(e.Date, MapEnum<ExpenseCategory, DR.ExpenseCategory>(e.Category), e.Amount, e.Description)).ToList());

    public static ConfirmedInvoiceResponse ToResponse(this ConfirmedInvoiceDto c) =>
        new(c.Service.ToResponse(), c.Expenses.Select(e => e.ToResponse()).ToList());

    // ---- Buyer + admin ----
    public static PassportAnswerResponse ToResponse(this PassportAnswerDto a) =>
        new(a.Answer, a.Sources.Select(s => s.ToResponse()).ToList(), a.AiUsed, a.Notice);

    public static KnowledgeDocumentResponse ToResponse(this KnowledgeDocumentDto d) =>
        new(d.Id, d.Title, d.Make, d.Model, MapEnum<DK.KnowledgeSourceType, KnowledgeSourceType>(d.SourceType), d.Chunks, d.CreatedAt);

    public static QueuedKnowledgeResponse ToResponse(this QueuedKnowledgeDto q) => new(q.Document.ToResponse(), q.Job.ToResponse());
}
