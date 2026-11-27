namespace Piston.Contracts.ReferenceData;

public sealed record MakeResponse(Guid Id, string Name, IReadOnlyList<string> Models);
