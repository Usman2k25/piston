using FluentValidation;
using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Domain.Common;
using Piston.Domain.Documents;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Vehicles;

/// <summary>Rules for the profile fields; create and update inherit them.</summary>
public abstract class VehicleFieldsValidator<T> : AbstractValidator<T>
    where T : IVehicleFields
{
    protected VehicleFieldsValidator(IClock clock)
    {
        RuleFor(x => x.Make).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Model).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Year).InclusiveBetween(Vehicle.OldestYear, clock.Today.Year + 1);
        RuleFor(x => x.Variant).MaximumLength(60);
        RuleFor(x => x.RegistrationNo).MaximumLength(20).PkPlate().When(x => !string.IsNullOrWhiteSpace(x.RegistrationNo));
        RuleFor(x => x.Colour).MaximumLength(40);
        RuleFor(x => x.FuelType).IsInEnum();
        RuleFor(x => x.Transmission).IsInEnum();
        RuleFor(x => x.PurchasePrice).GreaterThan(0).When(x => x.PurchasePrice is not null);
        RuleFor(x => x.PurchaseDate).LessThanOrEqualTo(clock.Today).When(x => x.PurchaseDate is not null)
            .WithMessage("Purchase date cannot be in the future.");
        RuleFor(x => x.PurchaseDate).NotNull().When(x => x.PurchasePrice is not null)
            .WithMessage("Give the purchase date together with the price.");
        RuleFor(x => x.PurchasedFrom).MaximumLength(200);
    }
}

public sealed class CreateVehicleValidator : VehicleFieldsValidator<CreateVehicleCommand>
{
    public CreateVehicleValidator(IClock clock)
        : base(clock) => RuleFor(x => x.CurrentOdometerKm).InclusiveBetween(0, Kilometres.Max);
}

public sealed class UpdateVehicleValidator(IClock clock) : VehicleFieldsValidator<UpdateVehicleCommand>(clock);

public sealed class SetVehiclePhotoValidator : AbstractValidator<SetVehiclePhotoCommand>
{
    public SetVehiclePhotoValidator()
    {
        RuleFor(x => x.ContentType).Must(FileTypes.Images.ContainsKey)
            .WithMessage("Use a JPEG, PNG, WebP or HEIC photo.");
        RuleFor(x => x.SizeBytes).InclusiveBetween(1, Document.MaxSizeBytes)
            .WithMessage("The photo must be smaller than 10 MB.");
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
    INotificationPublisher notifications,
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
            PkFormats.NormalisePlate(command.RegistrationNo) ?? command.RegistrationNo,
            command.Colour);

        if (command is { PurchasePrice: { } price, PurchaseDate: { } date })
        {
            vehicle.RecordPurchase(Money.Of(price), date, command.PurchasedFrom, now);
        }

        vehicles.Add(vehicle);
        records.Add(OdometerReading.Record(vehicle.Id, vehicle.CurrentOdometerKm, now, OdometerSource.Manual, previous: null));
        audit.Record(nameof(Vehicle), vehicle.Id, "Created", vehicle.Id);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await notifications.DashboardChangedAsync(vehicle.OwnerId, new DashboardChange(vehicle.Id, "Vehicle:Created"), cancellationToken);
        return VehicleDto.From(vehicle);
    }
}

public sealed class UpdateVehicleHandler(
    IValidator<UpdateVehicleCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    VehicleDtoMapper mapper,
    ICostCacheInvalidator costCache,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<UpdateVehicleCommand, Result<VehicleDto>>
{
    public async Task<Result<VehicleDto>> HandleAsync(UpdateVehicleCommand command, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await vehicles.GetForOwnerAsync(command.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        var now = clock.UtcNow;
        vehicle.UpdateDetails(command.Make, command.Model, command.Year, command.FuelType, command.Transmission,
            command.Variant, PkFormats.NormalisePlate(command.RegistrationNo) ?? command.RegistrationNo, command.Colour, now);
        if (command is { PurchasePrice: { } price, PurchaseDate: { } date })
        {
            vehicle.RecordPurchase(Money.Of(price), date, command.PurchasedFrom, now);
        }

        audit.Record(nameof(Vehicle), vehicle.Id, "Updated", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        costCache.Invalidate(vehicle.OwnerId, vehicle.Id);
        return await mapper.ToDtoAsync(vehicle, cancellationToken);
    }
}

/// <summary>Owner-chosen status (Owned, InPreparation, ForSale, AvailableForRent). The rules are in <see cref="Vehicle.ChangeStatus"/>.</summary>
public sealed class ChangeVehicleStatusHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    VehicleDtoMapper mapper,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    INotificationPublisher notifications,
    IClock clock) : ICommandHandler<ChangeVehicleStatusCommand, Result<VehicleDto>>
{
    public async Task<Result<VehicleDto>> HandleAsync(ChangeVehicleStatusCommand command, CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(command.Status))
        {
            return Error.Validation("Unknown status.", new Dictionary<string, string[]> { ["Status"] = ["Unknown status."] });
        }

        var vehicle = await vehicles.GetForOwnerAsync(command.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        vehicle.ChangeStatus(command.Status, clock.UtcNow);
        audit.Record(nameof(Vehicle), vehicle.Id, $"Status:{command.Status}", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await notifications.DashboardChangedAsync(vehicle.OwnerId, new DashboardChange(vehicle.Id, "Vehicle:Status"), cancellationToken);
        return await mapper.ToDtoAsync(vehicle, cancellationToken);
    }
}

/// <summary>
/// Deletes the car and (by cascade) all its records and document rows, then removes the stored files.
/// File clean-up runs after the database commit and never fails the request.
/// </summary>
public sealed class DeleteVehicleHandler(
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IDocumentRepository documents,
    IFileStorage storage,
    ICostCacheInvalidator costCache,
    IAuditLog audit,
    INotificationPublisher notifications,
    IUnitOfWork unitOfWork) : ICommandHandler<DeleteVehicleCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteVehicleCommand command, CancellationToken cancellationToken = default)
    {
        var vehicle = await vehicles.GetForOwnerAsync(command.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Result.Failure(Error.NotFound("Vehicle"));
        }

        var keys = (await documents.ListForVehicleAsync(vehicle.Id, cancellationToken)).Select(d => d.StorageKey).ToList();
        if (vehicle.PhotoKey is { } photo)
        {
            keys.Add(photo);
        }

        vehicles.Remove(vehicle);
        audit.Record(nameof(Vehicle), vehicle.Id, "Deleted", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        costCache.Invalidate(vehicle.OwnerId, vehicle.Id);
        await notifications.DashboardChangedAsync(vehicle.OwnerId, new DashboardChange(vehicle.Id, "Vehicle:Deleted"), cancellationToken);

        if (keys.Count > 0)
        {
            await storage.DeleteAsync(keys, cancellationToken);
        }

        return Result.Success();
    }
}

/// <summary>Uploads a new photo, points the car at it, then deletes the old file.</summary>
public sealed class SetVehiclePhotoHandler(
    IValidator<SetVehiclePhotoCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IFileStorage storage,
    VehicleDtoMapper mapper,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<SetVehiclePhotoCommand, Result<VehicleDto>>
{
    public async Task<Result<VehicleDto>> HandleAsync(SetVehiclePhotoCommand command, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(command, cancellationToken) is { } error)
        {
            return error;
        }

        var vehicle = await vehicles.GetForOwnerAsync(command.VehicleId, currentUser.UserId, cancellationToken);
        if (vehicle is null)
        {
            return Error.NotFound("Vehicle");
        }

        vehicle.EnsureEditable();
        var oldKey = vehicle.PhotoKey;
        var key = $"{vehicle.OwnerId}/{vehicle.Id}/photo-{Guid.NewGuid():N}{FileTypes.Images[command.ContentType]}";
        await storage.UploadAsync(key, command.Content, command.ContentType, cancellationToken);

        vehicle.SetPhoto(key, clock.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (oldKey is not null)
        {
            await storage.DeleteAsync([oldKey], cancellationToken);
        }

        return await mapper.ToDtoAsync(vehicle, cancellationToken);
    }
}

/// <summary>Another owner's car gives the same 404 as a missing car, so ids cannot be probed.</summary>
public sealed class GetVehicleHandler(ICurrentUser currentUser, IVehicleRepository vehicles, VehicleDtoMapper mapper)
    : IQueryHandler<GetVehicleQuery, Result<VehicleDto>>
{
    public async Task<Result<VehicleDto>> HandleAsync(GetVehicleQuery query, CancellationToken cancellationToken = default)
    {
        var vehicle = await vehicles.GetForOwnerAsync(query.VehicleId, currentUser.UserId, cancellationToken);
        return vehicle is null ? Error.NotFound("Vehicle") : await mapper.ToDtoAsync(vehicle, cancellationToken);
    }
}

public sealed class ListVehiclesHandler(ICurrentUser currentUser, IVehicleRepository vehicles, VehicleDtoMapper mapper)
    : IQueryHandler<ListVehiclesQuery, Result<IReadOnlyList<VehicleDto>>>
{
    public async Task<Result<IReadOnlyList<VehicleDto>>> HandleAsync(ListVehiclesQuery query, CancellationToken cancellationToken = default)
    {
        var list = await vehicles.ListForOwnerAsync(currentUser.UserId, cancellationToken);
        return Result<IReadOnlyList<VehicleDto>>.Success(await mapper.ToDtosAsync(list, cancellationToken));
    }
}
