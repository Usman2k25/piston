using System.Globalization;
using Piston.Contracts.Dashboard;
using Piston.Contracts.Jobs;
using Piston.Contracts.Sync;

namespace Piston.Client;

/// <summary>Typed client for the dashboard cards, charts and the filterable records table.</summary>
public sealed class DashboardApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<DashboardSummaryResponse> GetSummaryAsync(CancellationToken ct = default) =>
        GetAsync<DashboardSummaryResponse>("api/dashboard/summary", ct);

    public Task<DashboardRecordsResponse> GetRecordsAsync(DashboardRecordsFilter filter, CancellationToken ct = default) =>
        GetAsync<DashboardRecordsResponse>("api/dashboard/records" + ToQuery(filter), ct);

    /// <summary>Only the filters that are set, so the URL (and the offline cache key) stays short and stable.</summary>
    public static string ToQuery(DashboardRecordsFilter f)
    {
        var parts = new List<string>();
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                parts.Add($"{name}={Uri.EscapeDataString(value)}");
            }
        }

        Add("from", f.From?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add("to", f.To?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Add("vehicleId", f.VehicleId?.ToString());
        Add("kind", f.Kind?.ToString());
        Add("category", f.Category);
        Add("evidence", f.Evidence?.ToString());
        Add("search", f.Search);
        Add("sortBy", f.SortBy.ToString());
        Add("descending", f.Descending ? "true" : "false");
        Add("page", f.Page.ToString(CultureInfo.InvariantCulture));
        Add("pageSize", f.PageSize.ToString(CultureInfo.InvariantCulture));
        return "?" + string.Join("&", parts);
    }
}

/// <summary>Typed client for background jobs (live progress arrives through <see cref="Realtime.NotificationService"/>).</summary>
public sealed class JobsApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<IReadOnlyList<JobResponse>> ListAsync(int take = 20, CancellationToken ct = default) =>
        GetAsync<IReadOnlyList<JobResponse>>($"api/jobs?take={take}", ct);

    public Task<JobResponse> GetAsync(Guid jobId, CancellationToken ct = default) => GetAsync<JobResponse>($"api/jobs/{jobId}", ct);

    public Task<JobResponse> QueueDemoAsync(DemoJobRequest request, CancellationToken ct = default) =>
        PostAsync<DemoJobRequest, JobResponse>("api/jobs/demo", request, ct);
}

/// <summary>Typed client for offline sync (used by <see cref="Offline.SyncService"/>).</summary>
public sealed class SyncApiClient(HttpClient http) : PistonApiClient(http)
{
    public Task<SyncPushResponse> PushAsync(SyncPushRequest request, CancellationToken ct = default) =>
        PostAsync<SyncPushRequest, SyncPushResponse>("api/sync/push", request, ct);

    public Task<SyncPullResponse> PullAsync(DateTimeOffset? since, CancellationToken ct = default) =>
        GetAsync<SyncPullResponse>(since is { } s ? $"api/sync/pull?since={Uri.EscapeDataString(s.ToString("O", CultureInfo.InvariantCulture))}" : "api/sync/pull", ct);
}
