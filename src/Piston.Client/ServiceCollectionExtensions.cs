using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Piston.Client.Auth;
using Piston.Client.Offline;
using Piston.Client.Realtime;

namespace Piston.Client;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers every typed API client against one base URL. Both hosts (Web, Mobile) call this,
    /// each passing the URL that fits its platform, and each registers its own <see cref="ITokenStore"/>
    /// (and, on mobile, <see cref="ILocalStore"/> and <see cref="IConnectivity"/>) before calling it.
    /// </summary>
    public static IServiceCollection AddPistonClient(this IServiceCollection services, Uri baseUrl)
    {
        // Relative paths ("api/...") resolve correctly only if the base ends with "/".
        var normalised = baseUrl.AbsoluteUri.EndsWith('/') ? baseUrl : new Uri(baseUrl.AbsoluteUri + "/");

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton<IServerAddress>(new FixedServerAddress(normalised)); // mobile registers its own first
        services.TryAddSingleton<ITokenStore, InMemoryTokenStore>(); // hosts register a real store first
        services.AddSingleton<AuthSession>();
        services.AddTransient<AuthTokenHandler>();

        // Offline: the web keeps these defaults (online-only); mobile registers SQLite + MAUI connectivity first.
        services.TryAddSingleton<ILocalStore, NoLocalStore>();
        services.TryAddSingleton<IConnectivity, AlwaysOnline>();
        services.AddSingleton<CacheStatus>();
        services.AddSingleton<SyncService>();
        services.AddTransient<OfflineRecordWriter>();
        services.AddTransient<OfflineCacheHandler>();

        // Live updates over SignalR (one connection per app).
        services.AddPistonNotifications(normalised);

        // Anonymous clients (no bearer token needed).
        services.AddHttpClient<SystemApiClient>(client => client.BaseAddress = normalised);
        services.AddHttpClient<AuthApiClient>(client => client.BaseAddress = normalised);
        services.AddHttpClient<PublicPassportApiClient>(client => client.BaseAddress = normalised);

        // Authenticated clients: offline cache (outermost: it answers GETs from the device when offline),
        // then AuthTokenHandler adds the bearer token.
        Authenticated<VehiclesApiClient>(services, normalised);
        Authenticated<RecordsApiClient>(services, normalised);
        Authenticated<DocumentsApiClient>(services, normalised);
        Authenticated<ReferenceApiClient>(services, normalised);
        Authenticated<CustomersApiClient>(services, normalised);
        Authenticated<BookingsApiClient>(services, normalised);
        Authenticated<PortalApiClient>(services, normalised);
        Authenticated<PassportsApiClient>(services, normalised);
        Authenticated<ResellingApiClient>(services, normalised);
        Authenticated<DashboardApiClient>(services, normalised);
        Authenticated<JobsApiClient>(services, normalised);
        Authenticated<SyncApiClient>(services, normalised);
        Authenticated<AiApiClient>(services, normalised);
        Authenticated<AdminApiClient>(services, normalised);
        Authenticated<AccountApiClient>(services, normalised);

        return services;
    }

    private static void Authenticated<TClient>(IServiceCollection services, Uri baseUrl)
        where TClient : class =>
        services.AddHttpClient<TClient>(client => client.BaseAddress = baseUrl)
            .AddHttpMessageHandler<OfflineCacheHandler>()
            .AddHttpMessageHandler<AuthTokenHandler>();
}
