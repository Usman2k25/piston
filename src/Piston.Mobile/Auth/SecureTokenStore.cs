using System.Text.Json;
using Piston.Client.Auth;

namespace Piston.Mobile.Auth;

/// <summary>
/// Keeps the session in MAUI SecureStorage: Android Keystore-backed encrypted preferences on the
/// phone, DPAPI-protected storage on Windows. Tokens never sit in plain files.
/// </summary>
public sealed class SecureTokenStore : ITokenStore
{
    private const string Key = "piston.session";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<StoredSession?> LoadAsync()
    {
        try
        {
            var json = await SecureStorage.Default.GetAsync(Key);
            return string.IsNullOrEmpty(json) ? null : JsonSerializer.Deserialize<StoredSession>(json, Json);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or System.Security.Cryptography.CryptographicException)
        {
            // Keys can be lost (app reinstalled, backup restored): start signed out.
            SecureStorage.Default.Remove(Key);
            return null;
        }
    }

    public Task SaveAsync(StoredSession session) =>
        SecureStorage.Default.SetAsync(Key, JsonSerializer.Serialize(session, Json));

    public Task ClearAsync()
    {
        SecureStorage.Default.Remove(Key);
        return Task.CompletedTask;
    }
}
