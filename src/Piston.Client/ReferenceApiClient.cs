using Piston.Contracts.ReferenceData;

namespace Piston.Client;

/// <summary>Typed client for /api/reference (make/model pick lists).</summary>
public sealed class ReferenceApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<IReadOnlyList<MakeResponse>> ListMakesAsync(CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<MakeResponse>>("api/reference/makes", ct);
}
