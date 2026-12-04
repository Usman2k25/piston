using Piston.Application.Admin;
using Piston.Contracts.Admin;
using CR = Piston.Contracts.Records;
using DR = Piston.Domain.Records;

namespace Piston.Api.Http;

public static partial class ContractMapping
{
    public static UserSummaryResponse ToResponse(this UserSummary u) =>
        new(u.Id, u.Email, u.DisplayName, u.City, u.IsReseller, u.Roles, u.CreatedAt, u.Vehicles, u.IsLockedOut);

    public static ServiceIntervalResponse ToResponse(this IntervalDto i) =>
        new(i.Id, MapEnum<DR.ServiceCategory, CR.ServiceCategory>(i.Category), i.Title, i.IntervalKm, i.IntervalMonths);

    public static SaveIntervalCommand ToCommand(this SaveServiceIntervalRequest r, Guid? id) =>
        new(id, MapEnum<CR.ServiceCategory, DR.ServiceCategory>(r.Category), r.Title ?? string.Empty, r.IntervalKm, r.IntervalMonths);
}
