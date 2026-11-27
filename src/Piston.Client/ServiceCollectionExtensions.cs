using Microsoft.Extensions.DependencyInjection;

namespace Piston.Client;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers every typed API client against one base URL. Both hosts (Web, Mobile) call this,
    /// each passing the URL that fits its platform.
    /// </summary>
    public static IServiceCollection AddPistonClient(this IServiceCollection services, Uri baseUrl)
    {
        // Relative paths ("api/...") resolve correctly only if the base ends with "/".
        var normalised = baseUrl.AbsoluteUri.EndsWith('/') ? baseUrl : new Uri(baseUrl.AbsoluteUri + "/");

        services.AddHttpClient<SystemApiClient>(client => client.BaseAddress = normalised);

        // Phase 2+: AuthApiClient, VehiclesApiClient, ... (each with the AuthTokenHandler).
        return services;
    }
}
