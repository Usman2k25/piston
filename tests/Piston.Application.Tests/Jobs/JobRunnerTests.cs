using Piston.Application.Jobs;
using Piston.Application.Records;
using Piston.Domain.Common;
using Piston.Domain.Jobs;
using Piston.Domain.Records;

namespace Piston.Application.Tests.Jobs;

public class JobRunnerTests
{
    private readonly Harness _h = new();

    private sealed class ScriptedHandler(params bool[] attempts) : IJobHandler
    {
        private int _call;

        public JobType Type => JobType.IndexRecord;

        public Task<string> RunAsync(ProcessingJob job, CancellationToken cancellationToken) =>
            attempts[_call++] ? Task.FromResult("{\"ok\":true}") : throw new InvalidOperationException("boom " + _call);
    }

    private JobRunner Runner(IJobHandler handler) => new(_h.Jobs, [handler], _h.UnitOfWork, _h.Notifications, _h.Clock);

    private ProcessingJob Queued()
    {
        var job = new ProcessingJob(_h.Owner, JobType.IndexRecord, "{}");
        _h.Jobs.Add(job);
        return job;
    }

    [Fact]
    public async Task A_successful_job_goes_processing_then_completed_and_both_steps_are_saved_and_pushed()
    {
        var job = Queued();

        var outcome = await Runner(new ScriptedHandler(true)).RunAsync(job.Id, default);

        Assert.Equal(JobRunOutcome.Completed, outcome);
        Assert.Equal(JobStatus.Completed, job.Status);
        Assert.Equal("{\"ok\":true}", job.ResultJson);
        Assert.Equal(2, _h.UnitOfWork.Saves);
        Assert.Equal([JobStatus.Processing, JobStatus.Completed], _h.Notifications.Jobs.Select(n => n.Status));
    }

    [Fact]
    public async Task A_failing_job_is_retried_until_the_third_attempt_then_stays_failed()
    {
        var job = Queued();
        var runner = Runner(new ScriptedHandler(false, false, false));

        Assert.Equal(JobRunOutcome.WillRetry, await runner.RunAsync(job.Id, default));
        Assert.Equal(JobRunOutcome.WillRetry, await runner.RunAsync(job.Id, default));
        Assert.Equal(JobRunOutcome.Failed, await runner.RunAsync(job.Id, default));
        Assert.Equal(JobRunOutcome.Skipped, await runner.RunAsync(job.Id, default)); // nothing left to try

        Assert.Equal(JobStatus.Failed, job.Status);
        Assert.Equal(3, job.Attempts);
        Assert.Equal("boom 3", job.Error);
    }

    [Fact]
    public async Task A_job_that_fails_once_then_works_ends_completed()
    {
        var job = Queued();
        var runner = Runner(new ScriptedHandler(false, true));

        await runner.RunAsync(job.Id, default);
        var outcome = await runner.RunAsync(job.Id, default);

        Assert.Equal(JobRunOutcome.Completed, outcome);
        Assert.Equal(2, job.Attempts);
        Assert.Null(job.Error);
    }

    [Theory]
    [InlineData(1, 2)]
    [InlineData(2, 4)]
    public void Backoff_doubles_with_each_attempt(int attempts, int seconds)
    {
        Assert.Equal(TimeSpan.FromSeconds(seconds), JobRunner.Backoff(attempts));
    }

    [Fact]
    public async Task Recovery_requeues_interrupted_jobs_and_returns_everything_still_to_do()
    {
        var interrupted = Queued();
        interrupted.Start(_h.Clock.UtcNow);
        var waiting = Queued();
        var done = Queued();
        done.Start(_h.Clock.UtcNow);
        done.Complete("{}", _h.Clock.UtcNow);

        var ids = await Runner(new ScriptedHandler()).RecoverAsync(default);

        Assert.Equal(JobStatus.Queued, interrupted.Status);
        Assert.Equal(new[] { interrupted.Id, waiting.Id }.Order(), ids.Order());
        Assert.DoesNotContain(done.Id, ids);
        Assert.Equal(2, ids.Count);
    }

    [Fact]
    public async Task Adding_fuel_saves_an_index_job_in_the_same_save_then_queues_it_and_tells_the_dashboard()
    {
        var civic = _h.AddCivic();
        var add = new AddFuelEntryHandler(new AddFuelEntryValidator(_h.Clock), _h.Writer(), _h.Records);

        var result = await add.HandleAsync(new AddFuelEntryCommand(civic.Id, new DateOnly(2026, 11, 20), 60_400, 30, 8_400, true, null));

        var job = Assert.Single(_h.Jobs.Items);
        Assert.Equal(JobType.IndexRecord, job.Type);
        Assert.Contains(result.Value.Id.ToString(), job.PayloadJson);
        Assert.Equal(1, _h.UnitOfWork.Saves); // record + job together
        Assert.Equal(job.Id, Assert.Single(_h.Queue.Enqueued).JobId);
        Assert.Equal(JobStatus.Queued, Assert.Single(_h.Notifications.Jobs).Status);
        var (owner, change) = Assert.Single(_h.Notifications.Dashboard);
        Assert.Equal(_h.Owner, owner);
        Assert.Equal(civic.Id, change.VehicleId);
    }

    [Fact]
    public async Task An_odometer_reading_is_not_indexed_but_still_updates_the_dashboard()
    {
        var civic = _h.AddCivic();
        var add = new AddOdometerReadingHandler(new AddOdometerReadingValidator(_h.Clock), _h.Writer());

        await add.HandleAsync(new AddOdometerReadingCommand(civic.Id, 61_000, null));

        Assert.Empty(_h.Jobs.Items);
        Assert.Single(_h.Notifications.Dashboard);
    }

    [Fact]
    public async Task The_index_job_turns_a_service_into_one_line_of_text_for_the_owner_only()
    {
        var civic = _h.AddCivic();
        var service = new ServiceRecord(civic.Id, new DateOnly(2026, 9, 12), Kilometres.Of(78_200), ServiceType.Maintenance, ServiceCategory.Oil,
            "Oil change", Money.Of(1_500), workshop: "ABC Motors");
        service.AddItem("Engine oil 4L", 1, Money.Of(7_000));
        _h.Records.Services.Add(service);
        var payload = $"{{\"vehicleId\":\"{civic.Id}\",\"recordType\":\"ServiceRecord\",\"recordId\":\"{service.Id}\"}}";

        var mine = await new IndexRecordJobHandler(_h.Vehicles, _h.Records, _h.Indexer).RunAsync(new ProcessingJob(_h.Owner, JobType.IndexRecord, payload), default);
        var stranger = await new IndexRecordJobHandler(_h.Vehicles, _h.Records, _h.Indexer).RunAsync(new ProcessingJob(_h.Stranger, JobType.IndexRecord, payload), default);

        Assert.Contains("12 Sep 2026, 78,200 km, maintenance (Oil) Oil change at ABC Motors: Engine oil 4L, Rs 8,500", mine);
        Assert.Contains("no longer exists", stranger); // another owner's job cannot read this car
    }
}
