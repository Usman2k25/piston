using Piston.Domain.Common;
using Piston.Domain.Jobs;
using Piston.Domain.Passports;

namespace Piston.Domain.Tests.Common;

public class OtherEntityTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Passport_is_inactive_after_expiry_or_revoke()
    {
        var share = new PassportShare(Guid.NewGuid(), "hash", [PassportSection.Profile], [], Now.AddDays(7));

        Assert.True(share.IsActive(Now));
        Assert.False(share.IsActive(Now.AddDays(8)));

        share.Revoke(Now);
        Assert.False(share.IsActive(Now));
    }

    [Fact]
    public void Passport_needs_at_least_one_section()
    {
        Assert.Throws<DomainException>(() => new PassportShare(Guid.NewGuid(), "hash", [], [], null));
    }

    [Fact]
    public void Job_can_retry_until_max_attempts()
    {
        var job = new ProcessingJob(Guid.NewGuid(), JobType.InvoiceExtraction, "{}");

        for (var i = 0; i < ProcessingJob.MaxAttempts; i++)
        {
            job.Start(Now);
            job.Fail("timeout", Now);
        }

        Assert.Equal(ProcessingJob.MaxAttempts, job.Attempts);
        Assert.False(job.CanRetry);
    }

    [Fact]
    public void Completed_job_cannot_be_started_again()
    {
        var job = new ProcessingJob(Guid.NewGuid(), JobType.IndexRecord, "{}");
        job.Start(Now);
        job.Complete("{}", Now);

        Assert.Throws<DomainException>(() => job.Start(Now));
    }
}
