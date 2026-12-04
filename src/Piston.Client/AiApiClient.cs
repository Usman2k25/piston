using Piston.Contracts.Ai;
using Piston.Contracts.Admin;

namespace Piston.Client;

/// <summary>Typed client for the owner's AI assistant: chat, insights, maintenance planner, resale readiness, invoice reader.</summary>
public sealed class AiApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<AiStatusResponse> GetStatusAsync(CancellationToken ct = default) => GetAsync<AiStatusResponse>("api/ai/status", ct);

    public Task<AiAnswerResponse> AskAsync(AskAiRequest request, CancellationToken ct = default) =>
        PostAsync<AskAiRequest, AiAnswerResponse>("api/ai/chat", request, ct);

    public Task<IReadOnlyList<AiConversationSummaryResponse>> ListConversationsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<AiConversationSummaryResponse>>("api/ai/conversations", ct);

    public Task<AiConversationResponse> GetConversationAsync(Guid id, CancellationToken ct = default) =>
        GetAsync<AiConversationResponse>($"api/ai/conversations/{id}", ct);

    public Task<ReindexResponse> ReindexAsync(CancellationToken ct = default) =>
        PostAsync<object, ReindexResponse>("api/ai/reindex", new { }, ct);

    public Task<VehicleInsightsResponse> GetInsightsAsync(Guid vehicleId, bool explain = false, CancellationToken ct = default) =>
        GetAsync<VehicleInsightsResponse>($"api/vehicles/{vehicleId}/insights?explain={(explain ? "true" : "false")}", ct);

    public Task<MaintenancePlanResponse> GetMaintenancePlanAsync(Guid vehicleId, bool explain = false, CancellationToken ct = default) =>
        GetAsync<MaintenancePlanResponse>($"api/vehicles/{vehicleId}/maintenance-plan?explain={(explain ? "true" : "false")}", ct);

    public Task<MaintenancePlanResponse> SuggestSchedulesAsync(Guid vehicleId, CancellationToken ct = default) =>
        PostAsync<object, MaintenancePlanResponse>($"api/vehicles/{vehicleId}/maintenance-schedules/suggest", new { }, ct);

    public Task<MaintenancePlanResponse> AddScheduleAsync(Guid vehicleId, AddScheduleRequest request, CancellationToken ct = default) =>
        PostAsync<AddScheduleRequest, MaintenancePlanResponse>($"api/vehicles/{vehicleId}/maintenance-schedules", request, ct);

    public Task<MaintenancePlanResponse> ConfirmScheduleAsync(Guid scheduleId, ConfirmScheduleRequest request, CancellationToken ct = default) =>
        PutAsync<ConfirmScheduleRequest, MaintenancePlanResponse>($"api/maintenance-schedules/{scheduleId}/confirm", request, ct);

    public Task DeleteScheduleAsync(Guid scheduleId, CancellationToken ct = default) => DeleteAsync($"api/maintenance-schedules/{scheduleId}", ct);

    public Task<ResaleReadinessResponse> GetResaleReadinessAsync(Guid vehicleId, bool draft = false, CancellationToken ct = default) =>
        GetAsync<ResaleReadinessResponse>($"api/vehicles/{vehicleId}/resale-readiness?draft={(draft ? "true" : "false")}", ct);

    public Task<QueuedInvoiceResponse> UploadInvoiceAsync(Guid vehicleId, FileUpload file, CancellationToken ct = default) =>
        SendFileAsync<QueuedInvoiceResponse>(HttpMethod.Post, "api/ai/invoices", file,
            new Dictionary<string, string?> { ["vehicleId"] = vehicleId.ToString() }, ct);

    public Task<InvoiceStatusResponse> GetInvoiceAsync(Guid jobId, CancellationToken ct = default) =>
        GetAsync<InvoiceStatusResponse>($"api/ai/invoices/{jobId}", ct);

    public Task<ConfirmedInvoiceResponse> ConfirmInvoiceAsync(Guid jobId, ConfirmInvoiceRequest request, CancellationToken ct = default) =>
        PostAsync<ConfirmInvoiceRequest, ConfirmedInvoiceResponse>($"api/ai/invoices/{jobId}/confirm", request, ct);
}

/// <summary>Admin screens: global knowledge (guides) for the AI.</summary>
public sealed class AdminApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<IReadOnlyList<KnowledgeDocumentResponse>> ListKnowledgeAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<KnowledgeDocumentResponse>>("api/admin/knowledge", ct);

    public Task<QueuedKnowledgeResponse> UploadKnowledgeAsync(FileUpload file, string title, string? make, string? model, CancellationToken ct = default) =>
        SendFileAsync<QueuedKnowledgeResponse>(HttpMethod.Post, "api/admin/knowledge", file,
            new Dictionary<string, string?> { ["title"] = title, ["make"] = make, ["model"] = model }, ct);

    public Task DeleteKnowledgeAsync(Guid id, CancellationToken ct = default) => DeleteAsync($"api/admin/knowledge/{id}", ct);

    public Task<IReadOnlyList<UserSummaryResponse>> ListUsersAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<UserSummaryResponse>>("api/admin/users", ct);

    public Task AddMakeAsync(SaveMakeRequest request, CancellationToken ct = default) => PostAsync("api/admin/makes", request, ct);

    public Task UpdateMakeAsync(Guid id, SaveMakeRequest request, CancellationToken ct = default) => PutAsync($"api/admin/makes/{id}", request, ct);

    public Task DeleteMakeAsync(Guid id, CancellationToken ct = default) => DeleteAsync($"api/admin/makes/{id}", ct);

    public Task<IReadOnlyList<ServiceIntervalResponse>> ListIntervalsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ServiceIntervalResponse>>("api/admin/service-intervals", ct);

    public Task<ServiceIntervalResponse> AddIntervalAsync(SaveServiceIntervalRequest request, CancellationToken ct = default) =>
        PostAsync<SaveServiceIntervalRequest, ServiceIntervalResponse>("api/admin/service-intervals", request, ct);

    public Task<ServiceIntervalResponse> UpdateIntervalAsync(Guid id, SaveServiceIntervalRequest request, CancellationToken ct = default) =>
        PutAsync<SaveServiceIntervalRequest, ServiceIntervalResponse>($"api/admin/service-intervals/{id}", request, ct);

    public Task DeleteIntervalAsync(Guid id, CancellationToken ct = default) => DeleteAsync($"api/admin/service-intervals/{id}", ct);
}
