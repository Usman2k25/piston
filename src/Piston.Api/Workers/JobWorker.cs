using Piston.Application.Jobs;
using Piston.Infrastructure.Jobs;

namespace Piston.Api.Workers;

/// <summary>
/// The queue's consumer, running inside the API process (BackgroundService). At start-up it re-enqueues
/// every unfinished job from the database (a restart loses nothing), then takes job ids off the channel one
/// at a time. Each attempt runs in its own DI scope (own DbContext). A failed attempt with attempts left is
/// enqueued again after an exponential backoff (2 s, then 4 s); after 3 attempts the job stays Failed.
/// </summary>
public sealed class JobWorker(ChannelJobQueue queue, IServiceScopeFactory scopes, IConfiguration configuration, ILogger<JobWorker> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield(); // let the host finish starting before touching the database
        await RecoverAsync(stoppingToken);

        await foreach (var jobId in queue.ReadAllAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var runner = scope.ServiceProvider.GetRequiredService<JobRunner>();
                var outcome = await runner.RunAsync(jobId, stoppingToken);
                if (outcome == JobRunOutcome.WillRetry)
                {
                    var job = await scope.ServiceProvider.GetRequiredService<IJobRepository>().GetAsync(jobId, stoppingToken);
                    var delay = JobRunner.Backoff(job?.Attempts ?? 1);
                    logger.LogInformation("Job {JobId} failed, retrying in {Delay}", jobId, delay);
                    await queue.EnqueueAsync(jobId, delay, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // A database outage must not kill the worker; the job stays in the table and is recovered on the next start.
                logger.LogError(ex, "Job {JobId} could not be run", jobId);
            }
        }
    }

    private async Task RecoverAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("Default")))
        {
            return; // no database configured (host-only tests)
        }

        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var ids = await scope.ServiceProvider.GetRequiredService<JobRunner>().RecoverAsync(stoppingToken);
            foreach (var id in ids)
            {
                await queue.EnqueueAsync(id, TimeSpan.Zero, stoppingToken);
            }

            if (ids.Count > 0)
            {
                logger.LogInformation("Re-enqueued {Count} unfinished jobs", ids.Count);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not recover unfinished jobs at start-up");
        }
    }
}
