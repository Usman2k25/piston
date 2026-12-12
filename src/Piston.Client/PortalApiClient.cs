using System.Globalization;
using Piston.Contracts.Documents;
using Piston.Contracts.Rentals;

namespace Piston.Client;

/// <summary>Typed client for the customer portal (/api/portal): browse cars, request a rental, pay, receipts.</summary>
public sealed class PortalApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<IReadOnlyList<RentableCarResponse>> CarsAsync(string? search = null, string? city = null, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search))
        {
            query.Add("search=" + Uri.EscapeDataString(search));
        }

        if (!string.IsNullOrWhiteSpace(city))
        {
            query.Add("city=" + Uri.EscapeDataString(city));
        }

        return GetAsync<IReadOnlyList<RentableCarResponse>>("api/portal/cars" + (query.Count == 0 ? string.Empty : "?" + string.Join('&', query)), ct);
    }

    public Task<RentableCarResponse> CarAsync(Guid id, CancellationToken ct = default) => GetAsync<RentableCarResponse>($"api/portal/cars/{id}", ct);

    public Task<IReadOnlyList<MyBookingResponse>> BookingsAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<MyBookingResponse>>("api/portal/bookings", ct);

    public Task<MyBookingResponse> BookingAsync(Guid id, CancellationToken ct = default) => GetAsync<MyBookingResponse>($"api/portal/bookings/{id}", ct);

    public Task<MyBookingResponse> RequestAsync(Guid vehicleId, DateOnly start, DateOnly end, CancellationToken ct = default) =>
        PostAsync<RequestBookingRequest, MyBookingResponse>("api/portal/bookings", new RequestBookingRequest(vehicleId, start, end), ct);

    public Task<MyBookingResponse> CancelAsync(Guid id, CancellationToken ct = default) =>
        PostAsync<object, MyBookingResponse>($"api/portal/bookings/{id}/cancel", new { }, ct);

    public Task<MyBookingResponse> PayAsync(Guid id, PayRequest request, CancellationToken ct = default) =>
        PostAsync<PayRequest, MyBookingResponse>($"api/portal/bookings/{id}/pay", request, ct);

    public Task<DocumentDownloadResponse> ReceiptAsync(Guid bookingId, Guid paymentId, CancellationToken ct = default) =>
        GetAsync<DocumentDownloadResponse>($"api/portal/bookings/{bookingId}/payments/{paymentId}/receipt", ct);
}
