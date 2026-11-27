using Piston.Application.Common;

namespace Piston.Application.ReferenceData;

public sealed record ListMakesQuery;

public sealed record MakeDto(Guid Id, string Name, IReadOnlyList<string> Models);

/// <summary>Make/model pick list for the "add vehicle" form.</summary>
public sealed class ListMakesHandler(IReferenceDataRepository referenceData) : IQueryHandler<ListMakesQuery, Result<IReadOnlyList<MakeDto>>>
{
    public async Task<Result<IReadOnlyList<MakeDto>>> HandleAsync(ListMakesQuery query, CancellationToken cancellationToken = default)
    {
        var makes = await referenceData.ListMakesAsync(cancellationToken);
        IReadOnlyList<MakeDto> dtos = makes
            .Select(m => new MakeDto(m.Id, m.Name, m.Models.Select(x => x.Name).OrderBy(n => n).ToList()))
            .ToList();
        return Result<IReadOnlyList<MakeDto>>.Success(dtos);
    }
}
