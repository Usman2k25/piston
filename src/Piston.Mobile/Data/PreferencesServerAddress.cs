using Piston.Client;

namespace Piston.Mobile.Data;

/// <summary>
/// The API address chosen in Settings, kept in MAUI Preferences. Read once at start-up (the typed HTTP
/// clients are built with it), so a change applies after the app is restarted.
/// </summary>
public sealed class PreferencesServerAddress : IServerAddress
{
    private const string Key = "piston.api-address";

    public PreferencesServerAddress(Uri defaultAddress)
    {
        Default = defaultAddress;
        Current = Uri.TryCreate(Preferences.Default.Get(Key, string.Empty), UriKind.Absolute, out var saved) ? saved : defaultAddress;
    }

    public Uri Current { get; }

    public Uri Default { get; }

    public bool CanChange => true;

    public void Save(Uri? address)
    {
        if (address is null)
        {
            Preferences.Default.Remove(Key);
        }
        else
        {
            Preferences.Default.Set(Key, address.AbsoluteUri);
        }
    }
}
