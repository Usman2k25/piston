namespace Piston.Contracts.System;

/// <summary>Returned by GET /api/system/info. Lets a client check it can reach the API.</summary>
public sealed record ApiInfoResponse(string Name, string Version, string Environment, DateTimeOffset ServerTimeUtc);
