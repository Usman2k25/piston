using System.Text.Json.Serialization;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Piston.Client.Auth;
using Piston.Contracts.Notifications;

namespace Piston.Client.Realtime;

/// <summary>What the status chip shows.</summary>
public enum LiveState
{
    /// <summary>Not signed in, or not started.</summary>
    Off,
    Connecting,
    Live,
    Reconnecting,

    /// <summary>Could not connect; a retry is scheduled.</summary>
    Offline,
}

/// <summary>
/// The client side of SignalR, shared by web and mobile. Connects to /hubs/notifications while signed in
/// (the access token comes from <see cref="AuthSession"/>, refreshed when needed), reconnects automatically,
/// and raises plain C# events that pages subscribe to. Events arrive on a background thread: components
/// must call InvokeAsync(StateHasChanged).
/// </summary>
public sealed class NotificationService : IAsyncDisposable
{
    private static readonly TimeSpan RetryEvery = TimeSpan.FromSeconds(15);

    private readonly AuthSession _session;
    private readonly HubConnection _connection;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private CancellationTokenSource? _retry;

    public NotificationService(AuthSession session, Uri apiBaseUrl)
    {
        _session = session;
        _connection = new HubConnectionBuilder()
            .WithUrl(new Uri(apiBaseUrl, NotificationEvents.HubPath), options =>
                options.AccessTokenProvider = () => session.GetAccessTokenAsync())
            .WithAutomaticReconnect() // 0, 2, 10, 30 seconds; after that Closed, and our own retry loop takes over
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .Build();

        _connection.On<JobEvent>(NotificationEvents.JobQueued, e => JobChanged?.Invoke(e));
        _connection.On<JobEvent>(NotificationEvents.JobProcessing, e => JobChanged?.Invoke(e));
        _connection.On<JobEvent>(NotificationEvents.JobCompleted, e => JobChanged?.Invoke(e));
        _connection.On<JobEvent>(NotificationEvents.JobFailed, e => JobChanged?.Invoke(e));
        _connection.On<DashboardChangedEvent>(NotificationEvents.DashboardChanged, e => DashboardChanged?.Invoke(e));
        _connection.On<BookingChangedEvent>(NotificationEvents.BookingChanged, e => BookingChanged?.Invoke(e));
        _connection.On<RecordSyncedEvent>(NotificationEvents.RecordSynced, e => RecordSynced?.Invoke(e));

        _connection.Reconnecting += _ => SetState(LiveState.Reconnecting);
        _connection.Reconnected += _ => SetState(LiveState.Live, reconnected: true);
        _connection.Closed += _ =>
        {
            SetState(_session.IsSignedIn ? LiveState.Offline : LiveState.Off);
            ScheduleRetry();
            return Task.CompletedTask;
        };

        _session.Changed += () => _ = _session.IsSignedIn ? StartAsync() : StopAsync();
    }

    public LiveState State { get; private set; }

    public string? LastError { get; private set; }

    public event Action? StateChanged;

    /// <summary>Raised after a reconnect: screens may have missed events, so they reload.</summary>
    public event Action? Reconnected;

    public event Action<JobEvent>? JobChanged;

    public event Action<DashboardChangedEvent>? DashboardChanged;

    public event Action<BookingChangedEvent>? BookingChanged;

    public event Action<RecordSyncedEvent>? RecordSynced;

    /// <summary>Connects if signed in and not connected yet. Safe to call many times.</summary>
    public async Task StartAsync()
    {
        await _session.EnsureLoadedAsync();
        if (!_session.IsSignedIn)
        {
            return;
        }

        await _gate.WaitAsync();
        try
        {
            if (_connection.State != HubConnectionState.Disconnected)
            {
                return;
            }

            await SetState(LiveState.Connecting);
            await _connection.StartAsync();
            LastError = null;
            await SetState(LiveState.Live);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or TaskCanceledException or System.Net.WebSockets.WebSocketException)
        {
            LastError = ex.Message;
            await SetState(LiveState.Offline);
            ScheduleRetry();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task StopAsync()
    {
        _retry?.Cancel();
        await _gate.WaitAsync();
        try
        {
            await _connection.StopAsync();
            await SetState(LiveState.Off);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        _retry?.Cancel();
        await _connection.DisposeAsync();
    }

    private void ScheduleRetry()
    {
        if (!_session.IsSignedIn)
        {
            return;
        }

        _retry?.Cancel();
        var cts = _retry = new CancellationTokenSource();
        _ = Task.Delay(RetryEvery, cts.Token).ContinueWith(t => t.IsCanceled ? Task.CompletedTask : StartAsync(), TaskScheduler.Default);
    }

    private Task SetState(LiveState state, bool reconnected = false)
    {
        State = state;
        StateChanged?.Invoke();
        if (reconnected)
        {
            Reconnected?.Invoke();
        }

        return Task.CompletedTask;
    }
}

public static class NotificationServiceRegistration
{
    /// <summary>One connection per app (singleton), shared by the status chip and every page.</summary>
    public static IServiceCollection AddPistonNotifications(this IServiceCollection services, Uri apiBaseUrl) =>
        services.AddSingleton(sp => new NotificationService(sp.GetRequiredService<AuthSession>(), apiBaseUrl));
}
