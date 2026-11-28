using Piston.Contracts.Passports;
using Piston.Contracts.Reselling;
using Piston.Contracts.Vehicles;

namespace Piston.Client;

/// <summary>Typed client for the owner's passport shares.</summary>
public sealed class PassportsApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<CreatedPassportResponse> CreateAsync(Guid vehicleId, CreatePassportRequest request, CancellationToken ct = default) =>
        PostAsync<CreatePassportRequest, CreatedPassportResponse>($"api/vehicles/{vehicleId}/passports", request, ct);

    public Task<IReadOnlyList<PassportShareResponse>> ListForVehicleAsync(Guid vehicleId, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<PassportShareResponse>>($"api/vehicles/{vehicleId}/passports", ct);

    public Task<IReadOnlyList<PassportShareResponse>> ListAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<PassportShareResponse>>("api/passports", ct);

    public Task RevokeAsync(Guid id, CancellationToken ct = default) => DeleteAsync($"api/passports/{id}", ct);
}

/// <summary>
/// The buyer's side: no token handler, no sign-in. The PDF is a plain link (the browser downloads it).
/// </summary>
public sealed class PublicPassportApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<PublicPassportResponse> GetAsync(string token, CancellationToken ct = default) =>
        GetAsync<PublicPassportResponse>($"api/public/passports/{Uri.EscapeDataString(token)}", ct);

    /// <summary>The buyer assistant: answered only from this passport and the public guides.</summary>
    public Task<Contracts.Ai.PassportAnswerResponse> AskAsync(string token, string question, CancellationToken ct = default) =>
        PostAsync<Contracts.Ai.AskPassportRequest, Contracts.Ai.PassportAnswerResponse>(
            $"api/public/passports/{Uri.EscapeDataString(token)}/ask", new Contracts.Ai.AskPassportRequest(question), ct);

    public string PdfUrl(string token) => new Uri(Http.BaseAddress!, $"api/public/passports/{Uri.EscapeDataString(token)}/pdf").AbsoluteUri;
}

/// <summary>Typed client for sale, profit and the portfolio.</summary>
public sealed class ResellingApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<VehicleResponse> RecordSaleAsync(Guid vehicleId, RecordSaleRequest request, CancellationToken ct = default) =>
        PostAsync<RecordSaleRequest, VehicleResponse>($"api/vehicles/{vehicleId}/sale", request, ct);

    public Task<VehicleProfitResponse> GetProfitAsync(Guid vehicleId, CancellationToken ct = default) =>
        GetAsync<VehicleProfitResponse>($"api/vehicles/{vehicleId}/profit", ct);

    public Task<PortfolioResponse> GetPortfolioAsync(CancellationToken ct = default) =>
        GetAsync<PortfolioResponse>("api/portfolio", ct);
}
