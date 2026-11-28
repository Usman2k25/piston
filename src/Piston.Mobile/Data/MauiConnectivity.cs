using Piston.Client.Offline;

namespace Piston.Mobile.Data;

/// <summary>
/// <see cref="Piston.Client.Offline.IConnectivity"/> over MAUI's Connectivity API. When the phone gets its network back (airplane
/// mode off), <see cref="Changed"/> fires and SyncService pushes the queued operations.
/// </summary>
public sealed class MauiConnectivity : Piston.Client.Offline.IConnectivity
{
    private readonly Microsoft.Maui.Networking.IConnectivity _maui;
    private bool _last;

    public MauiConnectivity(Microsoft.Maui.Networking.IConnectivity maui)
    {
        _maui = maui;
        _last = IsOnline;
        _maui.ConnectivityChanged += (_, _) =>
        {
            var now = IsOnline;
            if (now != _last)
            {
                _last = now;
                Changed?.Invoke(now);
            }
        };
    }

    public bool IsOnline => _maui.NetworkAccess == NetworkAccess.Internet;

    public event Action<bool>? Changed;
}
