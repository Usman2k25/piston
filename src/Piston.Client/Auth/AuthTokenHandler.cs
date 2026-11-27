using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Piston.Client.Auth;

/// <summary>
/// Sits in every typed client's HTTP pipeline (DelegatingHandler): adds "Authorization: Bearer ..."
/// and, if the API still answers 401 (token revoked or clock skew), refreshes once and retries.
/// </summary>
public sealed class AuthTokenHandler(AuthSession session) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await session.GetAccessTokenAsync(cancellationToken: cancellationToken);
        if (token is null)
        {
            return await base.SendAsync(request, cancellationToken);
        }

        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await base.SendAsync(request, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized || !CanResend(request.Content))
        {
            return response;
        }

        var fresh = await session.GetAccessTokenAsync(forceRefresh: true, cancellationToken);
        if (fresh is null)
        {
            return response;
        }

        response.Dispose();
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", fresh);
        return await base.SendAsync(request, cancellationToken);
    }

    /// <summary>JSON and byte bodies can be sent twice; a one-shot stream (file upload) cannot.</summary>
    private static bool CanResend(HttpContent? content) => content is null or JsonContent or ByteArrayContent;
}
