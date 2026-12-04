namespace Piston.Client;

/// <summary>
/// Which API server the app talks to. The web PWA always uses the server it was loaded from, so it cannot be
/// changed there. The mobile app keeps the address in its preferences, so a phone on the same Wi-Fi can reach
/// the API running on a laptop (http://192.168.x.x:5080). A new address is used from the next start of the app.
/// </summary>
public interface IServerAddress
{
    /// <summary>The address in use right now.</summary>
    Uri Current { get; }

    /// <summary>The built-in address (the development machine).</summary>
    Uri Default { get; }

    bool CanChange { get; }

    /// <summary>Saves a new address for the next start; null returns to <see cref="Default"/>.</summary>
    void Save(Uri? address);
}

public sealed class FixedServerAddress(Uri address) : IServerAddress
{
    public Uri Current => address;

    public Uri Default => address;

    public bool CanChange => false;

    public void Save(Uri? address) => throw new InvalidOperationException("This app always uses the server it was loaded from.");
}
