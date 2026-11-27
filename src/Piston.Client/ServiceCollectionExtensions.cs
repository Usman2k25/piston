using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Piston.Client.Auth;

namespace Piston.Client;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers every typed API client against one base URL. Both hosts (Web, Mobile) call this,
    /// each passing the URL that fits its platform, and each registers its own <see cref="ITokenStore"/>.
    /// </summary>
    public static IServiceCollection AddPistonClient(this IServiceCollection services, Uri baseUrl)
    {
        // Relative paths ("api/...") resolve correctly only if the base ends with "/".
        var normalised = baseUrl.AbsoluteUri.EndsWith('/') ? baseUrl : new Uri(baseUrl.AbsoluteUri + "/");

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<ITokenStore, InMemoryTokenStore>(); // hosts register a real store first
        services.AddSingleton<AuthSession>();
        services.AddTransient<AuthTokenHandler>();

        // Anonymous clients (no bearer token needed).
        services.AddHttpClient<SystemApiClient>(client => client.BaseAddress = normalised);
        services.AddHttpClient<AuthApiClient>(client => client.BaseAddress = normalised);
        services.AddHttpClient<PublicPassportApiClient>(client => client.BaseAddress = normalised);

        // Authenticated clients: every request goes through AuthTokenHandler.
        services.AddHttpClient<VehiclesApiClient>(client => client.BaseAddress = normalised)
            .AddHttpMessageHandler<AuthTokenHandler>();
        services.AddHttpClient<RecordsApiClient>(client => client.BaseAddress = normalised)
            .AddHttpMessageHandler<AuthTokenHandler>();
        services.AddHttpClient<DocumentsApiClient>(client => client.BaseAddress = normalised)
            .AddHttpMessageHandler<AuthTokenHandler>();
        services.AddHttpClient<ReferenceApiClient>(client => client.BaseAddress = normalised)
            .AddHttpMessageHandler<AuthTokenHandler>();
        services.AddHttpClient<CustomersApiClient>(client => client.BaseAddress = normalised)
            .AddHttpMessageHandler<AuthTokenHandler>();
        services.AddHttpClient<BookingsApiClient>(client => client.BaseAddress = normalised)
            .AddHttpMessageHandler<AuthTokenHandler>();
        services.AddHttpClient<PassportsApiClient>(client => client.BaseAddress = normalised)
            .AddHttpMessageHandler<AuthTokenHandler>();
        services.AddHttpClient<ResellingApiClient>(client => client.BaseAddress = normalised)
            .AddHttpMessageHandler<AuthTokenHandler>();

        return services;
    }
}
