using FluentValidation;
using Piston.Application.Common;
using Piston.Domain.Common;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Vehicles;

public sealed class CreateVehicleValidator : AbstractValidator<CreateVehicleCommand>
{
    public CreateVehicleValidator(IClock clock)
    {
        RuleFor(x => x.Make).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Model).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Year).InclusiveBetween(Vehicle.OldestYear, clock.Today.Year + 1);
        RuleFor(x => x.Variant).MaximumLength(60);
        RuleFor(x => x.RegistrationNo).MaximumLength(20);
        RuleFor(x => x.Colour).MaximumLength(40);
        RuleFor(x => x.FuelType).IsInEnum();
        RuleFor(x => x.Transmission).IsInEnum();
        RuleFor(x => x.CurrentOdometerKm).InclusiveBetween(0, Kilometres.Max);
        RuleFor(x => x.PurchasePrice).GreaterThan(0).When(x => x.PurchasePrice is not null);
        RuleFor(x => x.PurchaseDate).LessThanOrEqualTo(clock.Today).When(x => x.PurchaseDate is not null)
            .WithMessage("Purchase date cannot be in the future.");
        RuleFor(x => x.PurchaseDate).NotNull().When(x => x.PurchasePrice is not null)
            .WithMessage("Give the purchase date together with the price.");
    }
}

/// <summary>
/// Adds a car for the signed-in owner. The owner id comes from the token, never from the request
/// body, so nobody can create cars in someone else's account. The starting odometer is stored as
/// the first reading so the history starts on day one.
/// </summary>
public sealed class CreateVehicleHandler(
    IValidator<CreateVehicleCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRecordRepository records,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<CreateVehicleCommand, Result<VehicleDto>>
{
    public async Task<Result<VehicleDto>> HandleAsync(CreateVehicleCommand command, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is { } error)
        {
            return error;
        }

        var now = clock.UtcNow;
        var vehicle = new Vehicle(
            currentUser.UserId,
            command.Make,
            command.Model,
            command.Year,
            command.FuelType,
            command.Transmission,
            Kilometres.Of(command.CurrentOdometerKm),
            command.Variant,
            command.RegistrationNo,
            command.Colour);

        if (command is { PurchasePrice: { } price, PurchaseDate: { } date })
        {
            vehicle.RecordPurchase(Money.Of(price), date, command.PurchasedFrom, now);
        }

        vehicles.Add(vehicle);
        records.Add(OdometerReading.Record(vehicle.Id, vehicle.CurrentOdometerKm, now, OdometerSource.Manual, previous: null));
        audit.Record(nameof(Vehicle), vehicle.Id, "Created", vehicle.Id);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return VehicleDto.From(vehicle);
    }
}

/// <summary>Another owner's car gives the same 404 as a missing car, so ids cannot be probed.</summary>
public sealed class GetVehicleHandler(ICurrentUser currentUser, IVehicleRepository vehicles)
    : IQueryHandler<GetVehicleQuery, Result<VehicleDto>>
{
    public async Task<Result<VehicleDto>> HandleAsync(GetVehicleQuery query, CancellationToken cancellationToken = default)
    {
        var vehicle = await vehicles.GetForOwnerAsync(query.VehicleId, currentUser.UserId, cancellationToken);
        return vehicle is null ? Error.NotFound("Vehicle") : VehicleDto.From(vehicle);
    }
}

public sealed class ListVehiclesHandler(ICurrentUser currentUser, IVehicleRepository vehicles)
    : IQueryHandler<ListVehiclesQuery, Result<IReadOnlyList<VehicleDto>>>
{
    public async Task<Result<IReadOnlyList<VehicleDto>>> HandleAsync(ListVehiclesQuery query, CancellationToken cancellationToken = default)
    {
        var list = await vehicles.ListForOwnerAsync(currentUser.UserId, cancellationToken);
        return Result<IReadOnlyList<VehicleDto>>.Success(list.Select(VehicleDto.From).ToList());
    }
}
