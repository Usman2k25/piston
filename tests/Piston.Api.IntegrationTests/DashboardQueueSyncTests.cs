using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using Piston.Api.IntegrationTests.Infrastructure;
using Piston.Contracts.Auth;
using Piston.Contracts.Dashboard;
using Piston.Contracts.Jobs;
using Piston.Contracts.Notifications;
using Piston.Contracts.Records;
using Piston.Contracts.Reselling;
using Piston.Contracts.Sync;
using Piston.Contracts.Vehicles;

namespace Piston.Api.IntegrationTests;

/// <summary>Phase 5 end to end on real Postgres: offline sync idempotency, the job queue, SignalR and the dashboard.</summary>
[Collection(DatabaseCollection.Name)]
public class DashboardQueueSyncTests(DatabaseApiFactory factory)
{
    private static readonly CreateVehicleRequest Civic =
        new("Honda", "Civic", 2018, "Oriel", "LEB-18-7788", FuelType.Petrol, Transmission.Automatic, "Grey", 60_000);

    /// <summary>"Today" the way the API sees it (Pakistan date), so the records land in the current month.</summary>
    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(TestJson.Options))!;

    private static async Task<VehicleResponse> CreateCivicAsync(HttpClient client) =>
        await ReadAsync<VehicleResponse>(await client.PostAsJsonAsync("/api/vehicles", Civic, TestJson.Options));

    private static SyncOperationRequest OfflineFuel(Guid opId, Guid car, decimal litres = 30) =>
        new(opId, SyncOperationKind.AddFuel, car, DateTimeOffset.UtcNow, Fuel: new FuelEntryRequest(Today, 60_300, litres, 8_400, true, "Offline PSO"));

    private static async Task<SyncOperationResult> PushAsync(HttpClient client, SyncOperationRequest op)
    {
        var response = await client.PostAsJsonAsync("/api/sync/push", new SyncPushRequest([op]), TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadAsync<SyncPushResponse>(response)).Results.Single();
    }

    [DatabaseFact]
    public async Task An_offline_entry_pushed_twice_is_saved_exactly_once()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("airplane");
        var car = await CreateCivicAsync(client);
        var op = OfflineFuel(Guid.NewGuid(), car.Id);

        var first = await PushAsync(client, op);
        var retry = await PushAsync(client, op); // the phone lost the first answer and sends the same operation again

        var fuel = (await client.GetFromJsonAsync<List<FuelEntryResponse>>($"/api/vehicles/{car.Id}/fuel", TestJson.Options))!;
        Assert.Equal(SyncOutcome.Applied, first.Outcome);
        Assert.Equal(SyncOutcome.Duplicate, retry.Outcome);
        Assert.Equal(first.ResultId, retry.ResultId);
        Assert.Equal(first.ResultId, Assert.Single(fuel).Id);
    }

    [DatabaseFact]
    public async Task An_offline_entry_for_a_car_sold_meanwhile_comes_back_as_a_conflict()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("conflict");
        var car = await CreateCivicAsync(client);
        var sale = await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/sale", new RecordSaleRequest(3_100_000, Today, "Bilal"), TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, sale.StatusCode);

        var result = await PushAsync(client, OfflineFuel(Guid.NewGuid(), car.Id));

        Assert.Equal(SyncOutcome.Conflict, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
    }

    [DatabaseFact]
    public async Task Pull_returns_the_cars_and_the_dashboard_for_the_phone_cache()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("pull");
        var car = await CreateCivicAsync(client);

        var pull = (await client.GetFromJsonAsync<SyncPullResponse>("/api/sync/pull", TestJson.Options))!;
        var later = (await client.GetFromJsonAsync<SyncPullResponse>(
            $"/api/sync/pull?since={Uri.EscapeDataString(pull.ServerTime.ToString("O"))}", TestJson.Options))!;

        Assert.Equal(car.Id, Assert.Single(pull.Vehicles).Id);
        Assert.Equal(1, pull.Dashboard.Vehicles);
        Assert.Empty(later.Vehicles); // nothing changed since
        Assert.Equal([car.Id], later.AllVehicleIds);
    }

    private static async Task<JobResponse> WaitForJobAsync(HttpClient client, Guid jobId, Func<JobResponse, bool> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var job = (await client.GetFromJsonAsync<JobResponse>($"/api/jobs/{jobId}", TestJson.Options))!;
            if (done(job) || DateTime.UtcNow > deadline)
            {
                return job;
            }

            await Task.Delay(250);
        }
    }

    [DatabaseFact]
    public async Task A_queued_job_is_run_by_the_worker_and_retried_after_a_failure()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("jobs");
        var (other, _) = await factory.CreateOwnerClientAsync("jobsnoop");

        var accepted = await client.PostAsJsonAsync("/api/jobs/demo", new DemoJobRequest(FailFirstAttempts: 1, Seconds: 0), TestJson.Options);
        Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        var queued = await ReadAsync<JobResponse>(accepted);

        var finished = await WaitForJobAsync(client, queued.Id, j => j.Status == JobStatus.Completed);

        Assert.Equal(JobStatus.Queued, queued.Status);
        Assert.Equal(JobStatus.Completed, finished.Status);
        Assert.Equal(2, finished.Attempts); // failed once, retried after the 2-second backoff
        Assert.Contains("Demo job", finished.ResultJson);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/jobs/{queued.Id}")).StatusCode);
    }

    [DatabaseFact]
    public async Task Every_new_record_queues_an_index_job_that_completes_with_its_text()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("index");
        var car = await CreateCivicAsync(client);
        await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/expenses", new ExpenseRequest(Today, ExpenseCategory.Washing, 700, "Full wash"), TestJson.Options);

        var job = (await client.GetFromJsonAsync<List<JobResponse>>("/api/jobs", TestJson.Options))!.Single(j => j.Type == JobType.IndexRecord);
        var done = await WaitForJobAsync(client, job.Id, j => j.Status is JobStatus.Completed or JobStatus.Failed);

        Assert.Equal(JobStatus.Completed, done.Status);
        Assert.Contains("expense Washing (Full wash), Rs 700", done.ResultJson);
    }

    private HubConnection Hub(AuthResponse auth) => new HubConnectionBuilder()
        .WithUrl(new Uri(factory.Server.BaseAddress, NotificationEvents.HubPath), o =>
        {
            o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
            o.Transports = HttpTransportType.LongPolling; // the in-memory test server has no real sockets
            o.AccessTokenProvider = () => Task.FromResult<string?>(auth.AccessToken);
        })
        .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
        .Build();

    [DatabaseFact]
    public async Task Adding_fuel_pushes_DashboardChanged_to_that_owner_only()
    {
        var (client, auth) = await factory.CreateOwnerClientAsync("live");
        var (_, strangerAuth) = await factory.CreateOwnerClientAsync("livesnoop");
        var car = await CreateCivicAsync(client);

        await using var mine = Hub(auth);
        await using var theirs = Hub(strangerAuth);
        var received = new TaskCompletionSource<DashboardChangedEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var jobQueued = new TaskCompletionSource<JobEvent>(TaskCreationOptions.RunContinuationsAsynchronously);
        var leaked = 0;
        mine.On<DashboardChangedEvent>(NotificationEvents.DashboardChanged, e => received.TrySetResult(e));
        mine.On<JobEvent>(NotificationEvents.JobQueued, e => jobQueued.TrySetResult(e));
        theirs.On<DashboardChangedEvent>(NotificationEvents.DashboardChanged, _ => Interlocked.Increment(ref leaked));
        await mine.StartAsync();
        await theirs.StartAsync();

        var add = await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/fuel", new FuelEntryRequest(Today, 60_200, 20, 5_600, true), TestJson.Options);
        var change = await received.Task.WaitAsync(TimeSpan.FromSeconds(15));
        var job = await jobQueued.Task.WaitAsync(TimeSpan.FromSeconds(15));
        await Task.Delay(1_000); // give a wrongly addressed message time to arrive

        Assert.Equal(HttpStatusCode.Created, add.StatusCode);
        Assert.Equal(car.Id, change.VehicleId);
        Assert.Equal(JobType.IndexRecord, job.Type);
        Assert.Equal(0, leaked);
    }

    [DatabaseFact]
    public async Task The_hub_refuses_a_connection_without_a_token()
    {
        await using var anonymous = new HubConnectionBuilder()
            .WithUrl(new Uri(factory.Server.BaseAddress, NotificationEvents.HubPath), o =>
            {
                o.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                o.Transports = HttpTransportType.LongPolling;
            })
            .Build();

        var error = await Assert.ThrowsAsync<HttpRequestException>(() => anonymous.StartAsync());
        Assert.Equal(HttpStatusCode.Unauthorized, error.StatusCode);
    }

    [DatabaseFact]
    public async Task The_dashboard_adds_up_this_month_and_the_records_table_filters_across_cars()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("dash");
        var civic = await CreateCivicAsync(client);
        var cultus = await ReadAsync<VehicleResponse>(await client.PostAsJsonAsync("/api/vehicles",
            new CreateVehicleRequest("Suzuki", "Cultus", 2019, "VXL", null, FuelType.Petrol, Transmission.Manual, "White", 45_000), TestJson.Options));
        await client.PostAsJsonAsync($"/api/vehicles/{civic.Id}/fuel", new FuelEntryRequest(Today, 60_300, 30, 8_400, true), TestJson.Options);
        await client.PostAsJsonAsync($"/api/vehicles/{civic.Id}/expenses", new ExpenseRequest(Today, ExpenseCategory.Washing, 700), TestJson.Options);
        await client.PostAsJsonAsync($"/api/vehicles/{cultus.Id}/expenses", new ExpenseRequest(Today, ExpenseCategory.Insurance, 25_000), TestJson.Options);

        var summary = (await client.GetFromJsonAsync<DashboardSummaryResponse>("/api/dashboard/summary", TestJson.Options))!;
        var all = (await client.GetFromJsonAsync<DashboardRecordsResponse>("/api/dashboard/records", TestJson.Options))!;
        var expenses = (await client.GetFromJsonAsync<DashboardRecordsResponse>("/api/dashboard/records?kind=Expense&sortBy=Amount&descending=false", TestJson.Options))!;
        var oneCar = (await client.GetFromJsonAsync<DashboardRecordsResponse>($"/api/dashboard/records?vehicleId={cultus.Id}", TestJson.Options))!;
        var badRange = await client.GetAsync($"/api/dashboard/records?from={Today:yyyy-MM-dd}&to={Today.AddDays(-1):yyyy-MM-dd}");

        Assert.Equal(2, summary.Vehicles);
        Assert.Equal(34_100, summary.SpendThisMonth); // 8,400 + 700 + 25,000
        Assert.Contains(summary.MonthlySpend, m => m.Category == "Insurance" && m.Amount == 25_000);
        Assert.Equal(3, all.TotalCount);
        Assert.Equal(34_100, all.TotalAmount);
        Assert.Equal([700m, 25_000m], expenses.Items.Select(r => r.Amount));
        Assert.Equal("2019 Suzuki Cultus VXL", Assert.Single(oneCar.Items).VehicleName);
        Assert.Equal(HttpStatusCode.BadRequest, badRange.StatusCode);
    }
}
