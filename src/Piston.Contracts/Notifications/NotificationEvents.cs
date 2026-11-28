using Piston.Contracts.Jobs;
using Piston.Contracts.Rentals;

namespace Piston.Contracts.Notifications;

/// <summary>
/// The SignalR hub (/hubs/notifications) and the names of the events it sends. Both sides use these
/// constants, so a typo is a compile error instead of a silent missed message.
/// </summary>
public static class NotificationEvents
{
    public const string HubPath = "hubs/notifications";

    public const string JobQueued = nameof(JobQueued);
    public const string JobProcessing = nameof(JobProcessing);
    public const string JobCompleted = nameof(JobCompleted);
    public const string JobFailed = nameof(JobFailed);
    public const string RecordSynced = nameof(RecordSynced);
    public const string BookingChanged = nameof(BookingChanged);
    public const string DashboardChanged = nameof(DashboardChanged);

    public static string ForJob(JobStatus status) => status switch
    {
        JobStatus.Queued => JobQueued,
        JobStatus.Processing => JobProcessing,
        JobStatus.Completed => JobCompleted,
        _ => JobFailed,
    };
}

public sealed record JobEvent(Guid JobId, JobType Type, JobStatus Status, int Attempts, string? Error, DateTimeOffset At);

public sealed record DashboardChangedEvent(Guid? VehicleId, string Reason, DateTimeOffset At);

public sealed record BookingChangedEvent(Guid BookingId, Guid VehicleId, BookingStatus Status, DateTimeOffset At);

public sealed record RecordSyncedEvent(int Applied, DateTimeOffset At);
