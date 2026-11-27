using Microsoft.Extensions.Caching.Memory;
using Piston.Application.Costs;

namespace Piston.Infrastructure.Caching;

/// <summary>Cache key of one car's cost summary. The owner id is part of it, so two owners can never share an entry.</summary>
public static class CostCacheKeys
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    public static string For(Guid ownerId, Guid vehicleId) => $"cost:{ownerId}:{vehicleId}";
}

/// <summary>
/// Decorator: same interface as <see cref="CostSummaryService"/> (Liskov), adds a 2-minute in-memory cache
/// in front of it. Nothing that calls ICostSummaryService knows or cares that a cache exists (Open/Closed).
/// Writes clear the entry through <see cref="MemoryCostCacheInvalidator"/>; the expiry is the safety net.
/// </summary>
public sealed class CachedCostSummaryService(CostSummaryService inner, IMemoryCache cache) : ICostSummaryService
{
    public async Task<CostSummaryDto> GetAsync(Guid ownerId, Guid vehicleId, CancellationToken cancellationToken = default)
    {
        var key = CostCacheKeys.For(ownerId, vehicleId);
        if (cache.TryGetValue(key, out CostSummaryDto? cached) && cached is not null)
        {
            return cached;
        }

        var summary = await inner.GetAsync(ownerId, vehicleId, cancellationToken);
        cache.Set(key, summary, CostCacheKeys.Lifetime);
        return summary;
    }
}

public sealed class MemoryCostCacheInvalidator(IMemoryCache cache) : ICostCacheInvalidator
{
    public void Invalidate(Guid ownerId, Guid vehicleId) => cache.Remove(CostCacheKeys.For(ownerId, vehicleId));
}
