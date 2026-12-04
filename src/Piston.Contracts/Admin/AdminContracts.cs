using Piston.Contracts.Records;

namespace Piston.Contracts.Admin;

public sealed record UserSummaryResponse(
    Guid Id, string Email, string DisplayName, string? City, bool IsReseller, IReadOnlyList<string> Roles,
    DateTimeOffset CreatedAt, int Vehicles, bool IsLockedOut);

/// <summary>Add (POST) or edit (PUT) a make; <see cref="Models"/> is the full new model list.</summary>
public sealed record SaveMakeRequest(string Name, IReadOnlyList<string> Models);

public sealed record ServiceIntervalResponse(Guid Id, ServiceCategory Category, string Title, int? IntervalKm, int? IntervalMonths);

public sealed record SaveServiceIntervalRequest(ServiceCategory Category, string Title, int? IntervalKm, int? IntervalMonths);
