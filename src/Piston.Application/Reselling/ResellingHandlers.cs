using FluentValidation;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Vehicles;
using Piston.Domain.Common;
using Piston.Domain.Costs;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Reselling;

public sealed record RecordSaleCommand(Guid VehicleId, decimal SalePrice, DateOnly SaleDate, string? SoldTo);

public sealed record GetVehicleProfitQuery(Guid VehicleId);

public sealed record GetPortfolioQuery;

/// <summary>One car's money story. <see cref="IsRealised"/> is true once the car is sold.</summary>
public sealed record VehicleProfitDto(
    Guid VehicleId,
    string VehicleName,
    VehicleStatus Status,
    decimal? PurchasePrice,
    decimal RunningCost,
    decimal RentalIncome,
    decimal? SalePrice,
    decimal Invested,
    decimal Profit,
    bool IsRealised,
    bool HasPurchasePrice);

public sealed record PortfolioDto(
    int Vehicles,
    int InStock,
    int Sold,
    int Rented,
    decimal TotalInvested,
    decimal SalesRevenue,
    decimal RentalIncome,
    decimal RealisedProfit,
    decimal StockValueAtCost,
    IReadOnlyList<VehicleProfitDto> Cars);

public sealed class RecordSaleValidator : AbstractValidator<RecordSaleCommand>
{
    public RecordSaleValidator(IClock clock)
    {
        RuleFor(x => x.SalePrice).GreaterThan(0);
        RuleFor(x => x.SaleDate).LessThanOrEqualTo(clock.Today).WithMessage("Sale date cannot be in the future.");
        RuleFor(x => x.SoldTo).MaximumLength(200);
    }
}

/// <summary>
/// Marks the car Sold (after which its history is read-only). Refused while a booking still holds the
/// car (confirmed or checked out): those must be returned or cancelled first.
/// </summary>
public sealed class RecordSaleHandler(
    IValidator<RecordSaleCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRentalRepository rentals,
    VehicleDtoMapper mapper,
    ICostCacheInvalidator costCache,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    INotificationPublisher notifications,
    IClock clock) : ICommandHandler<RecordSaleCommand, Result<VehicleDto>>
{
    public async Task<Result<VehicleDto>> HandleAsync(RecordSaleCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await vehicles.GetForOwnerAsync(c.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var bookings = await rentals.ListBookingsForVehicleAsync(vehicle.Id, cancellationToken);
        if (bookings.Any(b => b.BlocksCalendar))
        {
            return Error.Conflict("open_bookings", "This car still has confirmed or active bookings. Return or cancel them first.");
        }

        vehicle.RecordSale(Money.Of(c.SalePrice), c.SaleDate, c.SoldTo, clock.UtcNow);
        audit.Record(nameof(Vehicle), vehicle.Id, "Sold", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        costCache.Invalidate(vehicle.OwnerId, vehicle.Id);
        await notifications.DashboardChangedAsync(vehicle.OwnerId, new DashboardChange(vehicle.Id, "Vehicle:Sold"), cancellationToken);
        return await mapper.ToDtoAsync(vehicle, cancellationToken);
    }
}

/// <summary>Builds <see cref="VehicleProfitDto"/>s: costs from the (cached) cost summary, income from the bookings' ledgers.</summary>
public sealed class ProfitCalculator(ICostSummaryService costs, IRentalRepository rentals)
{
    public async Task<VehicleProfitDto> ForAsync(Vehicle v, IEnumerable<RentalBooking>? bookings, CancellationToken ct)
    {
        var summary = await costs.GetAsync(v.OwnerId, v.Id, ct);
        bookings ??= await rentals.ListBookingsForVehicleAsync(v.Id, ct);
        var position = new VehiclePosition(v.IsSold, v.PurchasePrice, v.SalePrice, Money.Of(summary.TotalCost), CostCalculator.RentalIncome(bookings));

        return new VehicleProfitDto(
            v.Id,
            v.DisplayName,
            v.Status,
            v.PurchasePrice?.Amount,
            summary.TotalCost,
            position.RentalIncome,
            v.SalePrice?.Amount,
            position.Invested.Amount,
            position.Profit,
            v.IsSold,
            v.PurchasePrice is not null);
    }
}

public sealed class GetVehicleProfitHandler(ICurrentUser currentUser, IVehicleRepository vehicles, ProfitCalculator profits)
    : IQueryHandler<GetVehicleProfitQuery, Result<VehicleProfitDto>>
{
    public async Task<Result<VehicleProfitDto>> HandleAsync(GetVehicleProfitQuery q, CancellationToken cancellationToken = default)
    {
        var vehicle = await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken);
        return vehicle is null ? Error.NotFound("Vehicle") : await profits.ForAsync(vehicle, null, cancellationToken);
    }
}

/// <summary>Every car of the owner as one investment portfolio (all numbers from C#, see <see cref="Portfolio"/>).</summary>
public sealed class GetPortfolioHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IRentalRepository rentals, ProfitCalculator profits)
    : IQueryHandler<GetPortfolioQuery, Result<PortfolioDto>>
{
    public async Task<Result<PortfolioDto>> HandleAsync(GetPortfolioQuery q, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var cars = await vehicles.ListForOwnerAsync(owner, cancellationToken);
        var bookings = (await rentals.ListBookingsForOwnerAsync(owner, cancellationToken: cancellationToken)).ToLookup(b => b.VehicleId);

        var rows = new List<VehicleProfitDto>();
        foreach (var car in cars)
        {
            rows.Add(await profits.ForAsync(car, bookings[car.Id], cancellationToken));
        }

        var summary = Portfolio.Summarise(rows
            .Select(r => new VehiclePosition(r.IsRealised, ToMoney(r.PurchasePrice), ToMoney(r.SalePrice), Money.Of(r.RunningCost), r.RentalIncome))
            .ToList());

        return new PortfolioDto(
            summary.Vehicles,
            summary.InStock,
            summary.Sold,
            cars.Count(c => c.Status == VehicleStatus.Rented),
            summary.TotalInvested.Amount,
            summary.SalesRevenue.Amount,
            summary.RentalIncome,
            summary.RealisedProfit,
            summary.StockValueAtCost.Amount,
            rows);
    }

    private static Money? ToMoney(decimal? amount) => amount is { } a ? Money.Of(a) : null;
}
