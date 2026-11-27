using Piston.Contracts.Documents;
using Piston.Contracts.Vehicles;

namespace Piston.Client;

/// <summary>Typed client for /api/vehicles: the car itself, its photo, timeline, cost summary and documents list.</summary>
public sealed class VehiclesApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<IReadOnlyList<VehicleResponse>> ListAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<VehicleResponse>>("api/vehicles", cancellationToken);

    public Task<VehicleResponse> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<VehicleResponse>($"api/vehicles/{id}", cancellationToken);

    public Task<VehicleResponse> CreateAsync(CreateVehicleRequest request, CancellationToken cancellationToken = default) =>
        PostAsync<CreateVehicleRequest, VehicleResponse>("api/vehicles", request, cancellationToken);

    public Task<VehicleResponse> UpdateAsync(Guid id, UpdateVehicleRequest request, CancellationToken cancellationToken = default) =>
        PutAsync<UpdateVehicleRequest, VehicleResponse>($"api/vehicles/{id}", request, cancellationToken);

    public Task DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        DeleteAsync($"api/vehicles/{id}", cancellationToken);

    public Task<VehicleResponse> ChangeStatusAsync(Guid id, VehicleStatus status, CancellationToken cancellationToken = default) =>
        PutAsync<ChangeVehicleStatusRequest, VehicleResponse>($"api/vehicles/{id}/status", new(status), cancellationToken);

    public Task<VehicleResponse> SetPhotoAsync(Guid id, FileUpload photo, CancellationToken cancellationToken = default) =>
        SendFileAsync<VehicleResponse>(HttpMethod.Put, $"api/vehicles/{id}/photo", photo, cancellationToken: cancellationToken);

    public Task<IReadOnlyList<TimelineEntryResponse>> GetTimelineAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<TimelineEntryResponse>>($"api/vehicles/{id}/timeline", cancellationToken);

    public Task<CostSummaryResponse> GetCostSummaryAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<CostSummaryResponse>($"api/vehicles/{id}/cost-summary", cancellationToken);

    public Task<IReadOnlyList<DocumentResponse>> ListDocumentsAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<DocumentResponse>>($"api/vehicles/{id}/documents", cancellationToken);
}
