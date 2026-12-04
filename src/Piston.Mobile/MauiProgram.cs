using Microsoft.Extensions.Logging;
using Piston.Client;
using Piston.Client.Auth;
using Piston.Client.Offline;
using Piston.Mobile.Data;
using Piston.Mobile.Auth;
using Piston.SharedUI;

namespace Piston.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts => fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular"));

        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddSingleton<ITokenStore, SecureTokenStore>(); // before AddPistonClient
        builder.Services.AddSingleton<ILocalStore>(_ => new LocalStore()); // SQLite: offline cache + pending queue
        builder.Services.AddSingleton<Piston.Client.Offline.IConnectivity>(_ => new MauiConnectivity(Connectivity.Current));
        builder.Services.AddPistonUi();
        var server = new PreferencesServerAddress(DefaultApiAddress()); // Settings can point the app at another API
        builder.Services.AddSingleton<IServerAddress>(server);
        builder.Services.AddPistonClient(server.Current);

#if DEBUG
        builder.Services.AddBlazorWebViewDeveloperTools();
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }

    /// <summary>
    /// Built-in API address: the development machine over plain HTTP (no dev certificate to trust). The Android
    /// emulator reaches the host PC at 10.0.2.2. A real phone uses the laptop's Wi-Fi address, set in Settings.
    /// </summary>
    private static Uri DefaultApiAddress() =>
        DeviceInfo.Platform == DevicePlatform.Android
            ? new Uri("http://10.0.2.2:5080/")
            : new Uri("http://localhost:5080/");
}
