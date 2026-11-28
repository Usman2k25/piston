using Piston.Domain.Jobs;
using Piston.Domain.Rentals;

namespace Piston.Application.Common;

/// <summary>A job moved to another status (Queued → Processing → Completed / Failed).</summary>
public sealed record JobNotification(Guid JobId, JobType Type, JobStatus Status, int Attempts, string? Error)
{
    public static JobNotification From(ProcessingJob job) => new(job.Id, job.Type, job.Status, job.Attempts, job.Error);
}

/// <summary>Something the dashboard shows changed (a record, a sale, a payment). <see cref="Reason"/> is for logs.</summary>
public sealed record DashboardChange(Guid? VehicleId, string Reason);

/// <summary>A booking was created or moved to another status.</summary>
public sealed record BookingChange(Guid BookingId, Guid VehicleId, BookingStatus Status);

/// <summary>
/// Pushes live events to every open screen of one owner (web tab, phone). Implemented with SignalR in
/// the API. Fire-and-forget: a failed push must never fail the request that caused it, so
/// implementations swallow and log their own errors.
/// </summary>
public interface INotificationPublisher
{
    Task JobChangedAsync(Guid ownerId, JobNotification job, CancellationToken cancellationToken = default);

    Task DashboardChangedAsync(Guid ownerId, DashboardChange change, CancellationToken cancellationToken = default);

    Task BookingChangedAsync(Guid ownerId, BookingChange change, CancellationToken cancellationToken = default);

    /// <summary>Offline operations from a phone were applied (<paramref name="applied"/> new records).</summary>
    Task RecordsSyncedAsync(Guid ownerId, int applied, CancellationToken cancellationToken = default);
}
