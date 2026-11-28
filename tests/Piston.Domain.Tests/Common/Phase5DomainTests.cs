using Piston.Domain.Common;
using Piston.Domain.Jobs;
using Piston.Domain.Maintenance;
using Piston.Domain.Records;
using Piston.Domain.Sync;

namespace Piston.Domain.Tests.Common;

public class Phase5DomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Today = new(2026, 11, 27);

    private static ProcessingJob Job() => new(Guid.NewGuid(), JobType.IndexRecord, "{}");

    [Fact]
    public void A_job_interrupted_while_processing_goes_back_to_the_queue()
    {
        var job = Job();
        job.Start(Now);

        job.Requeue(Now);

        Assert.Equal(JobStatus.Queued, job.Status);
        Assert.Equal(1, job.Attempts); // the interrupted attempt still counts
    }

    [Fact]
    public void A_job_interrupted_on_its_last_attempt_fails_instead_of_looping()
    {
        var job = Job();
        for (var i = 0; i < ProcessingJob.MaxAttempts - 1; i++)
        {
            job.Start(Now);
            job.Fail("boom", Now);
        }

        job.Start(Now);
        job.Requeue(Now);

        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.False(job.CanRetry);
    }

    [Fact]
    public void Only_a_processing_job_can_be_requeued()
    {
        Assert.Throws<DomainException>(() => Job().Requeue(Now));
    }

    [Fact]
    public void A_processed_operation_remembers_its_result()
    {
        var op = new ProcessedOperation(Guid.NewGuid(), Guid.NewGuid(), null);
        var record = Guid.NewGuid();

        op.SetResult(record, Now);

        Assert.Equal(record, op.ResultId);
        Assert.Throws<DomainException>(() => new ProcessedOperation(Guid.Empty, Guid.NewGuid(), null));
    }

    private static MaintenanceSchedule Oil(int? km = 5_000, int? months = 6) =>
        new(Guid.NewGuid(), ServiceCategory.Oil, "Engine oil", km, months, isOwnerConfirmed: true);

    [Fact]
    public void Maintenance_never_done_is_flagged_as_no_history()
    {
        var due = MaintenanceDue.Calculate(Oil(), null, null, 60_000, Today);

        Assert.Equal(MaintenanceState.NoHistory, due.State);
        Assert.True(due.NeedsAttention);
    }

    [Fact]
    public void Maintenance_is_overdue_when_the_km_interval_has_passed()
    {
        // Last oil change at 54,000 km on 1 Oct: due at 59,000 km, car is at 60,000.
        var due = MaintenanceDue.Calculate(Oil(), new DateOnly(2026, 10, 1), 54_000, 60_000, Today);

        Assert.Equal(MaintenanceState.Overdue, due.State);
        Assert.Equal(59_000, due.DueAtKm);
        Assert.Equal(-1_000, due.KmLeft);
    }

    [Fact]
    public void Maintenance_is_due_soon_when_the_date_is_within_30_days_whichever_comes_first()
    {
        // Plenty of km left, but 6 months after 10 Jun 2026 is 10 Dec 2026: 13 days away.
        var due = MaintenanceDue.Calculate(Oil(), new DateOnly(2026, 6, 10), 58_000, 60_000, Today);

        Assert.Equal(MaintenanceState.DueSoon, due.State);
        Assert.Equal(new DateOnly(2026, 12, 10), due.DueOn);
        Assert.Equal(13, due.DaysLeft);
        Assert.Equal(3_000, due.KmLeft);
    }

    [Fact]
    public void Maintenance_is_ok_when_both_limits_are_far_away()
    {
        var due = MaintenanceDue.Calculate(Oil(km: 10_000, months: null), new DateOnly(2026, 11, 1), 59_000, 60_000, Today);

        Assert.Equal(MaintenanceState.Ok, due.State);
        Assert.Null(due.DueOn);
        Assert.False(due.NeedsAttention);
    }
}
