using System.Globalization;
using Piston.Contracts.Documents;
using Piston.Contracts.Rentals;

namespace Piston.Client;

/// <summary>Typed client for /api/customers.</summary>
public sealed class CustomersApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<IReadOnlyList<CustomerResponse>> ListAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<CustomerResponse>>("api/customers", ct);

    public Task<CustomerDetailResponse> GetAsync(Guid id, CancellationToken ct = default) =>
        GetAsync<CustomerDetailResponse>($"api/customers/{id}", ct);

    public Task<CustomerResponse> CreateAsync(CustomerRequest request, CancellationToken ct = default) =>
        PostAsync<CustomerRequest, CustomerResponse>("api/customers", request, ct);

    public Task<CustomerResponse> UpdateAsync(Guid id, CustomerRequest request, CancellationToken ct = default) =>
        PutAsync<CustomerRequest, CustomerResponse>($"api/customers/{id}", request, ct);

    public Task DeleteAsync(Guid id, CancellationToken ct = default) => DeleteAsync($"api/customers/{id}", ct);
}

/// <summary>Typed client for bookings, rental settings and availability.</summary>
public sealed class BookingsApiClient(HttpClient http) : PistonApiClient(http)
{
    /// <summary>Null when the car has no rental settings yet.</summary>
    public Task<RentalSettingsResponse?> GetSettingsAsync(Guid vehicleId, CancellationToken ct = default) =>
        GetOrNullAsync<RentalSettingsResponse>($"api/vehicles/{vehicleId}/rental-settings", ct);

    public Task<RentalSettingsResponse> SetSettingsAsync(Guid vehicleId, RentalSettingsRequest request, CancellationToken ct = default) =>
        PutAsync<RentalSettingsRequest, RentalSettingsResponse>($"api/vehicles/{vehicleId}/rental-settings", request, ct);

    public Task<AvailabilityResponse> GetAvailabilityAsync(Guid vehicleId, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        GetAsync<AvailabilityResponse>($"api/vehicles/{vehicleId}/availability?from={Day(from)}&to={Day(to)}", ct);

    public Task<IReadOnlyList<BookingResponse>> ListAsync(Guid? vehicleId = null, DateOnly? from = null, DateOnly? to = null, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (vehicleId is { } v)
        {
            query.Add($"vehicleId={v}");
        }

        if (from is { } f)
        {
            query.Add($"from={Day(f)}");
        }

        if (to is { } t)
        {
            query.Add($"to={Day(t)}");
        }

        return GetAsync<IReadOnlyList<BookingResponse>>("api/bookings" + (query.Count == 0 ? string.Empty : "?" + string.Join('&', query)), ct);
    }

    public Task<BookingResponse> GetAsync(Guid id, CancellationToken ct = default) => GetAsync<BookingResponse>($"api/bookings/{id}", ct);

    public Task<BookingResponse> CreateAsync(CreateBookingRequest request, CancellationToken ct = default) =>
        PostAsync<CreateBookingRequest, BookingResponse>("api/bookings", request, ct);

    public Task<BookingResponse> ConfirmAsync(Guid id, CancellationToken ct = default) => StepAsync(id, "confirm", ct);

    public Task<BookingResponse> CheckOutAsync(Guid id, CheckOutRequest request, CancellationToken ct = default) =>
        PostAsync<CheckOutRequest, BookingResponse>($"api/bookings/{id}/checkout", request, ct);

    public Task<BookingResponse> ReturnAsync(Guid id, ReturnRequest request, CancellationToken ct = default) =>
        PostAsync<ReturnRequest, BookingResponse>($"api/bookings/{id}/return", request, ct);

    public Task<BookingResponse> CloseAsync(Guid id, CancellationToken ct = default) => StepAsync(id, "close", ct);

    public Task<BookingResponse> CancelAsync(Guid id, CancellationToken ct = default) => StepAsync(id, "cancel", ct);

    public Task<BookingResponse> AddPaymentAsync(Guid id, PaymentRequest request, CancellationToken ct = default) =>
        PostAsync<PaymentRequest, BookingResponse>($"api/bookings/{id}/payments", request, ct);

    /// <summary>Generates the agreement PDF and stores it with the booking's documents.</summary>
    public Task<DocumentResponse> SaveAgreementAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<object, DocumentResponse>($"api/bookings/{id}/agreement", new { }, ct);

    private Task<BookingResponse> StepAsync(Guid id, string step, CancellationToken ct) =>
        PostAsync<object, BookingResponse>($"api/bookings/{id}/{step}", new { }, ct);

    private static string Day(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
}
