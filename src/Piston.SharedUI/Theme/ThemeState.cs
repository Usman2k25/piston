namespace Piston.SharedUI.Theme;

/// <summary>
/// The light/dark choice, shared by every layout so sign-in, the app and the public passport match.
/// Light is the default. One instance per app (scoped = per browser tab / per app window).
/// </summary>
public sealed class ThemeState
{
    public bool IsDark { get; private set; }

    public event Action? Changed;

    public void Toggle()
    {
        IsDark = !IsDark;
        Changed?.Invoke();
    }
}
