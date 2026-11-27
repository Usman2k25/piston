using Piston.Contracts.System;

namespace Piston.Client;

/// <summary>Typed client for /api/system.</summary>
public sealed class SystemApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<ApiInfoResponse> GetInfoAsync(CancellationToken cancellationToken = default) =>
        GetAsync<ApiInfoResponse>("api/system/info", cancellationToken);
}
