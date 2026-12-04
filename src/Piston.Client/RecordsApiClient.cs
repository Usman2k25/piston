using Piston.Contracts.Records;

namespace Piston.Client;

/// <summary>Typed client for a car's odometer, fuel, service and expense records.</summary>
public sealed class RecordsApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<IReadOnlyList<OdometerReadingResponse>> ListOdometerAsync(Guid vehicleId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<OdometerReadingResponse>>($"api/vehicles/{vehicleId}/odometer", ct);

    public Task<OdometerReadingResponse> AddOdometerAsync(Guid vehicleId, AddOdometerReadingRequest request, CancellationToken ct = default) =>
        PostAsync<AddOdometerReadingRequest, OdometerReadingResponse>($"api/vehicles/{vehicleId}/odometer", request, ct);

    public Task<OdometerReadingResponse> UpdateOdometerAsync(Guid readingId, AddOdometerReadingRequest request, CancellationToken ct = default) =>
        PutAsync<AddOdometerReadingRequest, OdometerReadingResponse>($"api/records/odometer/{readingId}", request, ct);

    public Task DeleteOdometerAsync(Guid readingId, CancellationToken ct = default) => DeleteAsync($"api/records/odometer/{readingId}", ct);

    public Task<IReadOnlyList<FuelEntryResponse>> ListFuelAsync(Guid vehicleId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<FuelEntryResponse>>($"api/vehicles/{vehicleId}/fuel", ct);

    public Task<FuelEntryResponse> AddFuelAsync(Guid vehicleId, FuelEntryRequest request, CancellationToken ct = default) =>
        PostAsync<FuelEntryRequest, FuelEntryResponse>($"api/vehicles/{vehicleId}/fuel", request, ct);

    public Task<FuelEntryResponse> UpdateFuelAsync(Guid recordId, FuelEntryRequest request, CancellationToken ct = default) =>
        PutAsync<FuelEntryRequest, FuelEntryResponse>($"api/records/fuel/{recordId}", request, ct);

    public Task<IReadOnlyList<ServiceRecordResponse>> ListServicesAsync(Guid vehicleId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ServiceRecordResponse>>($"api/vehicles/{vehicleId}/services", ct);

    public Task<ServiceRecordResponse> AddServiceAsync(Guid vehicleId, ServiceRecordRequest request, CancellationToken ct = default) =>
        PostAsync<ServiceRecordRequest, ServiceRecordResponse>($"api/vehicles/{vehicleId}/services", request, ct);

    public Task<ServiceRecordResponse> UpdateServiceAsync(Guid recordId, ServiceRecordRequest request, CancellationToken ct = default) =>
        PutAsync<ServiceRecordRequest, ServiceRecordResponse>($"api/records/services/{recordId}", request, ct);

    public Task<IReadOnlyList<ExpenseResponse>> ListExpensesAsync(Guid vehicleId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<ExpenseResponse>>($"api/vehicles/{vehicleId}/expenses", ct);

    public Task<ExpenseResponse> AddExpenseAsync(Guid vehicleId, ExpenseRequest request, CancellationToken ct = default) =>
        PostAsync<ExpenseRequest, ExpenseResponse>($"api/vehicles/{vehicleId}/expenses", request, ct);

    public Task<ExpenseResponse> UpdateExpenseAsync(Guid recordId, ExpenseRequest request, CancellationToken ct = default) =>
        PutAsync<ExpenseRequest, ExpenseResponse>($"api/records/expenses/{recordId}", request, ct);

    public Task DeleteFuelAsync(Guid recordId, CancellationToken ct = default) => DeleteAsync($"api/records/fuel/{recordId}", ct);

    public Task DeleteServiceAsync(Guid recordId, CancellationToken ct = default) => DeleteAsync($"api/records/services/{recordId}", ct);

    public Task DeleteExpenseAsync(Guid recordId, CancellationToken ct = default) => DeleteAsync($"api/records/expenses/{recordId}", ct);
}
