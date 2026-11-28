using Microsoft.AspNetCore.SignalR;
using Piston.Api.Http;
using Piston.Application.Common;
using Piston.Contracts.Notifications;
using CJ = Piston.Contracts.Jobs;
using CR = Piston.Contracts.Rentals;

namespace Piston.Api.Hubs;

/// <summary>
/// <see cref="INotificationPublisher"/> over SignalR. It lives in the API because it needs the hub. Each event
/// goes only to the owner's own connections. A failure is logged and swallowed: the change is already
/// saved, and screens also refresh the next time they load.
/// </summary>
public sealed class SignalRNotificationPublisher(
    IHubContext<NotificationsHub> hub, TimeProvider time, ILogger<SignalRNotificationPublisher> logger) : INotificationPublisher
{
    public Task JobChangedAsync(Guid ownerId, JobNotification job, CancellationToken cancellationToken = default)
    {
        var status = ContractMapping.MapEnum<Domain.Jobs.JobStatus, CJ.JobStatus>(job.Status);
        var type = ContractMapping.MapEnum<Domain.Jobs.JobType, CJ.JobType>(job.Type);
        return SendAsync(ownerId, NotificationEvents.ForJob(status), new JobEvent(job.JobId, type, status, job.Attempts, job.Error, time.GetUtcNow()));
    }

    public Task DashboardChangedAsync(Guid ownerId, DashboardChange change, CancellationToken cancellationToken = default) =>
        SendAsync(ownerId, NotificationEvents.DashboardChanged, new DashboardChangedEvent(change.VehicleId, change.Reason, time.GetUtcNow()));

    public Task BookingChangedAsync(Guid ownerId, BookingChange change, CancellationToken cancellationToken = default) =>
        SendAsync(ownerId, NotificationEvents.BookingChanged, new BookingChangedEvent(
            change.BookingId, change.VehicleId, ContractMapping.MapEnum<Domain.Rentals.BookingStatus, CR.BookingStatus>(change.Status), time.GetUtcNow()));

    public Task RecordsSyncedAsync(Guid ownerId, int applied, CancellationToken cancellationToken = default) =>
        SendAsync(ownerId, NotificationEvents.RecordSynced, new RecordSyncedEvent(applied, time.GetUtcNow()));

    private async Task SendAsync(Guid ownerId, string eventName, object payload)
    {
        try
        {
            // Not the request's token: a cancelled request must not cancel the message about what it saved.
            await hub.Clients.User(ownerId.ToString()).SendAsync(eventName, payload, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not push {Event} to {Owner}", eventName, ownerId);
        }
    }
}
