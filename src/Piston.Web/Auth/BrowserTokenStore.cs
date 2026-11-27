using System.Text.Json;
using Microsoft.JSInterop;
using Piston.Client.Auth;

namespace Piston.Web.Auth;

/// <summary>
/// Keeps the session in the browser's localStorage so a page reload stays signed in.
/// The access token is short-lived (60 min) and the refresh token rotates on every use.
/// </summary>
public sealed class BrowserTokenStore(IJSRuntime js) : ITokenStore
{
    private const string Key = "piston.session";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<StoredSession?> LoadAsync()
    {
        var json = await js.InvokeAsync<string?>("localStorage.getItem", Key);
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<StoredSession>(json, Json);
        }
        catch (JsonException)
        {
            await ClearAsync(); // corrupted or from an older version: start signed out
            return null;
        }
    }

    public async Task SaveAsync(StoredSession session) =>
        await js.InvokeVoidAsync("localStorage.setItem", Key, JsonSerializer.Serialize(session, Json));

    public async Task ClearAsync() => await js.InvokeVoidAsync("localStorage.removeItem", Key);
}
