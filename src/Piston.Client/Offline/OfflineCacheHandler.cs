using System.Globalization;
using System.Net;
using System.Text;
using Piston.Client.Auth;

namespace Piston.Client.Offline;

/// <summary>
/// Read-through cache for GET requests, in the HttpClient pipeline (outside <see cref="AuthTokenHandler"/>).
/// Online: the response is passed on and its JSON saved in <see cref="ILocalStore"/>. Offline (or the server
/// unreachable): the last saved JSON is returned instead, so every page keeps working without knowing about
/// the cache. Keys include the user id, so two accounts on one phone never see each other's data.
/// Does nothing when the store is not persistent (web).
/// </summary>
public sealed class OfflineCacheHandler(ILocalStore store, IConnectivity connectivity, AuthSession session, CacheStatus status, TimeProvider time)
    : DelegatingHandler
{
    public const string CachedAtHeader = "X-Piston-Cached-At";

    public static string KeyFor(Guid userId, string pathAndQuery) => $"{userId:N}:{pathAndQuery.TrimStart('/')}";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!store.IsPersistent || request.Method != HttpMethod.Get || session.User is not { } user || request.RequestUri is null)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        var key = KeyFor(user.Id, request.RequestUri.PathAndQuery);
        if (connectivity.IsOnline)
        {
            try
            {
                var response = await base.SendAsync(request, cancellationToken);
                if (response.IsSuccessStatusCode && response.Content.Headers.ContentType?.MediaType == "application/json")
                {
                    var json = await response.Content.ReadAsStringAsync(cancellationToken);
                    await store.SaveCachedAsync(key, json, time.GetUtcNow());
                    response.Content = new StringContent(json, Encoding.UTF8, "application/json"); // the original body was read
                }

                status.ServedLive();
                return response;
            }
            catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
            {
                // Server unreachable although the device has a network: fall back to the cache below.
                if (await store.GetCachedAsync(key) is null)
                {
                    throw;
                }
            }
        }

        var cached = await store.GetCachedAsync(key)
            ?? throw new HttpRequestException("You are offline and this screen has not been saved on this device yet.");
        status.ServedFromCache(cached.SavedAt);
        var fromCache = new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(cached.Json, Encoding.UTF8, "application/json"),
            RequestMessage = request,
        };
        fromCache.Headers.Add(CachedAtHeader, cached.SavedAt.ToString("O", CultureInfo.InvariantCulture));
        return fromCache;
    }
}
