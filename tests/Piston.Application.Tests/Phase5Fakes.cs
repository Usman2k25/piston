using Piston.Application.Common;
using Piston.Application.Jobs;
using Piston.Application.Sync;
using Piston.Domain.Jobs;
using Piston.Domain.Maintenance;
using Piston.Domain.Sync;

namespace Piston.Application.Tests;

internal sealed class FakeJobRepository : IJobRepository
{
    public List<ProcessingJob> Items { get; } = [];

    public Task<ProcessingJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(j => j.Id == jobId));

    public Task<ProcessingJob?> GetForOwnerAsync(Guid jobId, Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(j => j.Id == jobId && j.OwnerId == ownerId));

    public Task<IReadOnlyList<ProcessingJob>> ListForOwnerAsync(Guid ownerId, int take, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProcessingJob>>(Items.Where(j => j.OwnerId == ownerId).Take(take).ToList());

    public Task<IReadOnlyList<ProcessingJob>> ListUnfinishedAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ProcessingJob>>(Items
            .Where(j => j.Status is JobStatus.Queued or JobStatus.Processing || (j.Status == JobStatus.Failed && j.Attempts < ProcessingJob.MaxAttempts))
            .ToList());

    public void Add(ProcessingJob job) => Items.Add(job);
}

internal sealed class FakeJobQueue : IJobQueue
{
    public List<(Guid JobId, TimeSpan Delay)> Enqueued { get; } = [];

    public ValueTask EnqueueAsync(Guid jobId, TimeSpan delay = default, CancellationToken cancellationToken = default)
    {
        Enqueued.Add((jobId, delay));
        return ValueTask.CompletedTask;
    }
}

internal sealed class FakeNotificationPublisher : INotificationPublisher
{
    public List<JobNotification> Jobs { get; } = [];

    public List<(Guid Owner, DashboardChange Change)> Dashboard { get; } = [];

    public List<BookingChange> Bookings { get; } = [];

    public List<int> Synced { get; } = [];

    public Task JobChangedAsync(Guid ownerId, JobNotification job, CancellationToken cancellationToken = default)
    {
        Jobs.Add(job);
        return Task.CompletedTask;
    }

    public Task DashboardChangedAsync(Guid ownerId, DashboardChange change, CancellationToken cancellationToken = default)
    {
        Dashboard.Add((ownerId, change));
        return Task.CompletedTask;
    }

    public Task BookingChangedAsync(Guid ownerId, BookingChange change, CancellationToken cancellationToken = default)
    {
        Bookings.Add(change);
        return Task.CompletedTask;
    }

    public Task RecordsSyncedAsync(Guid ownerId, int applied, CancellationToken cancellationToken = default)
    {
        Synced.Add(applied);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Behaves like the EF one with the unit of work: an added marker becomes "saved" only when SaveChanges
/// runs (<see cref="Commit"/>), and Remove before that forgets it.
/// </summary>
internal sealed class FakeProcessedOperationRepository : IProcessedOperationRepository
{
    private readonly List<ProcessedOperation> _added = [];

    public List<ProcessedOperation> Saved { get; } = [];

    public Task<ProcessedOperation?> GetAsync(Guid clientOperationId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Saved.FirstOrDefault(p => p.ClientOperationId == clientOperationId));

    public void Add(ProcessedOperation operation) => _added.Add(operation);

    public void Remove(ProcessedOperation operation) => _added.Remove(operation);

    public void Commit()
    {
        Saved.AddRange(_added);
        _added.Clear();
    }
}

/// <summary>A unit of work that also "saves" the processed-operation markers, like one DbContext would.</summary>
internal sealed class CommittingUnitOfWork(FakeProcessedOperationRepository processed) : IUnitOfWork
{
    public int Saves { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        processed.Commit();
        return Task.FromResult(1);
    }
}

internal sealed class FakeMaintenanceRepository : IMaintenanceRepository
{
    public List<(Guid OwnerId, MaintenanceSchedule Schedule)> Items { get; } = [];

    public Task<IReadOnlyList<MaintenanceSchedule>> ListConfirmedForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MaintenanceSchedule>>(Items.Where(i => i.OwnerId == ownerId && i.Schedule.IsOwnerConfirmed).Select(i => i.Schedule).ToList());

    public Task<IReadOnlyList<MaintenanceSchedule>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<MaintenanceSchedule>>(Items.Where(i => i.Schedule.VehicleId == vehicleId).Select(i => i.Schedule).ToList());

    public Task<MaintenanceSchedule?> GetAsync(Guid scheduleId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Select(i => i.Schedule).FirstOrDefault(s => s.Id == scheduleId));

    /// <summary>The owner is not known here (the real table has none either); tests that need it add to <see cref="Items"/>.</summary>
    public void Add(MaintenanceSchedule schedule) => Items.Add((Guid.Empty, schedule));

    public void Remove(MaintenanceSchedule schedule) => Items.RemoveAll(i => i.Schedule.Id == schedule.Id);
}
