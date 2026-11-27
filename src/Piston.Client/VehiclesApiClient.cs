using Piston.Contracts.Vehicles;

namespace Piston.Client;

/// <summary>Typed client for /api/vehicles (create/list/get now; the rest in Phase 3).</summary>
public sealed class VehiclesApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<IReadOnlyList<VehicleResponse>> ListAsync(CancellationToken cancellationToken = default) =>
        GetAsync<IReadOnlyList<VehicleResponse>>("api/vehicles", cancellationToken);

    public Task<VehicleResponse> GetAsync(Guid id, CancellationToken cancellationToken = default) =>
        GetAsync<VehicleResponse>($"api/vehicles/{id}", cancellationToken);

    public Task<VehicleResponse> CreateAsync(CreateVehicleRequest request, CancellationToken cancellationToken = default) =>
        PostAsync<CreateVehicleRequest, VehicleResponse>("api/vehicles", request, cancellationToken);
}
