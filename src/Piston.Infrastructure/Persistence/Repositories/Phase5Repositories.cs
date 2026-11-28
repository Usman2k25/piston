using Microsoft.EntityFrameworkCore;
using Piston.Application.Common;
using Piston.Application.Jobs;
using Piston.Application.Sync;
using Piston.Domain.Jobs;
using Piston.Domain.Maintenance;
using Piston.Domain.Sync;

namespace Piston.Infrastructure.Persistence.Repositories;

public sealed class JobRepository(PistonDbContext db) : IJobRepository
{
    public Task<ProcessingJob?> GetAsync(Guid jobId, CancellationToken cancellationToken = default) =>
        db.ProcessingJobs.FirstOrDefaultAsync(j => j.Id == jobId, cancellationToken);

    public Task<ProcessingJob?> GetForOwnerAsync(Guid jobId, Guid ownerId, CancellationToken cancellationToken = default) =>
        db.ProcessingJobs.AsNoTracking().FirstOrDefaultAsync(j => j.Id == jobId && j.OwnerId == ownerId, cancellationToken);

    public async Task<IReadOnlyList<ProcessingJob>> ListForOwnerAsync(Guid ownerId, int take, CancellationToken cancellationToken = default) =>
        await db.ProcessingJobs.AsNoTracking()
            .Where(j => j.OwnerId == ownerId)
            .OrderByDescending(j => j.CreatedAt)
            .Take(take)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProcessingJob>> ListUnfinishedAsync(CancellationToken cancellationToken = default) =>
        await db.ProcessingJobs
            .Where(j => j.Status == JobStatus.Queued || j.Status == JobStatus.Processing
                        || (j.Status == JobStatus.Failed && j.Attempts < ProcessingJob.MaxAttempts))
            .OrderBy(j => j.CreatedAt)
            .ToListAsync(cancellationToken);

    public void Add(ProcessingJob job) => db.ProcessingJobs.Add(job);
}

public sealed class ProcessedOperationRepository(PistonDbContext db) : IProcessedOperationRepository
{
    public Task<ProcessedOperation?> GetAsync(Guid clientOperationId, CancellationToken cancellationToken = default) =>
        db.ProcessedOperations.AsNoTracking().FirstOrDefaultAsync(p => p.ClientOperationId == clientOperationId, cancellationToken);

    public void Add(ProcessedOperation operation) => db.ProcessedOperations.Add(operation);

    /// <summary>Removing an entity that was only Added (never saved) simply detaches it.</summary>
    public void Remove(ProcessedOperation operation) => db.ProcessedOperations.Remove(operation);
}

public sealed class MaintenanceRepository(PistonDbContext db) : IMaintenanceRepository
{
    public async Task<IReadOnlyList<MaintenanceSchedule>> ListConfirmedForOwnerAsync(Guid ownerId, CancellationToken cancellationToken = default) =>
        await db.MaintenanceSchedules.AsNoTracking()
            .Where(s => s.IsOwnerConfirmed && db.Vehicles.Any(v => v.Id == s.VehicleId && v.OwnerId == ownerId))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MaintenanceSchedule>> ListForVehicleAsync(Guid vehicleId, CancellationToken cancellationToken = default) =>
        await db.MaintenanceSchedules.AsNoTracking().Where(s => s.VehicleId == vehicleId).ToListAsync(cancellationToken);

    public Task<MaintenanceSchedule?> GetAsync(Guid scheduleId, CancellationToken cancellationToken = default) =>
        db.MaintenanceSchedules.FirstOrDefaultAsync(s => s.Id == scheduleId, cancellationToken);

    public void Add(MaintenanceSchedule schedule) => db.MaintenanceSchedules.Add(schedule);

    public void Remove(MaintenanceSchedule schedule) => db.MaintenanceSchedules.Remove(schedule);
}
