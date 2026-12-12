using FluentValidation;
using Piston.Application.Common;
using Piston.Domain.Rentals;
using Piston.Domain.Vehicles;

namespace Piston.Application.Rentals;

public abstract class CustomerFieldsValidator<T> : AbstractValidator<T>
    where T : ICustomerFields
{
    protected CustomerFieldsValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(120).PkName();
        RuleFor(x => x.Phone).NotEmpty().PkPhone();
        RuleFor(x => x.Cnic).PkCnic().When(x => !string.IsNullOrWhiteSpace(x.Cnic));
        RuleFor(x => x.LicenceNo).PkLicence().When(x => !string.IsNullOrWhiteSpace(x.LicenceNo));
        RuleFor(x => x.Notes).MaximumLength(2000);
    }
}

public sealed class CreateCustomerValidator : CustomerFieldsValidator<CreateCustomerCommand>;

public sealed class UpdateCustomerValidator : CustomerFieldsValidator<UpdateCustomerCommand>;

/// <summary>A renter record belongs to the signed-in owner; the owner id comes from the token.</summary>
public sealed class CreateCustomerHandler(
    IValidator<CreateCustomerCommand> validator,
    ICurrentUser currentUser,
    IRentalRepository rentals,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<CreateCustomerCommand, Result<CustomerDto>>
{
    public async Task<Result<CustomerDto>> HandleAsync(CreateCustomerCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var customer = new Customer(currentUser.UserId, c.FullName, PkFormats.NormalisePhone(c.Phone) ?? c.Phone, PkFormats.NormaliseCnic(c.Cnic) ?? c.Cnic, c.LicenceNo, c.Notes);
        rentals.Add(customer);
        audit.Record(nameof(Customer), customer.Id, "Created");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return CustomerDto.From(customer);
    }
}

public sealed class UpdateCustomerHandler(
    IValidator<UpdateCustomerCommand> validator,
    ICurrentUser currentUser,
    IRentalRepository rentals,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<UpdateCustomerCommand, Result<CustomerDto>>
{
    public async Task<Result<CustomerDto>> HandleAsync(UpdateCustomerCommand c, CancellationToken cancellationToken = default)
    {
        if (await validator.ValidateToErrorAsync(c, cancellationToken) is { } error)
        {
            return error;
        }

        var customer = await rentals.GetCustomerForOwnerAsync(c.CustomerId, currentUser.UserId, cancellationToken);
        if (customer is null)
        {
            return Error.NotFound("Customer");
        }

        customer.Update(c.FullName, PkFormats.NormalisePhone(c.Phone) ?? c.Phone, PkFormats.NormaliseCnic(c.Cnic) ?? c.Cnic, c.LicenceNo, c.Notes, clock.UtcNow);
        audit.Record(nameof(Customer), customer.Id, "Updated");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return CustomerDto.From(customer);
    }
}

/// <summary>Only a customer without bookings can be deleted: rental history must not lose its renter.</summary>
public sealed class DeleteCustomerHandler(
    ICurrentUser currentUser,
    IRentalRepository rentals,
    IAuditLog audit,
    IUnitOfWork unitOfWork) : ICommandHandler<DeleteCustomerCommand, Result>
{
    public async Task<Result> HandleAsync(DeleteCustomerCommand c, CancellationToken cancellationToken = default)
    {
        var customer = await rentals.GetCustomerForOwnerAsync(c.CustomerId, currentUser.UserId, cancellationToken);
        if (customer is null)
        {
            return Result.Failure(Error.NotFound("Customer"));
        }

        if (await rentals.CustomerHasBookingsAsync(customer.Id, cancellationToken))
        {
            return Result.Failure(Error.Conflict("customer_has_bookings", "This customer has bookings, so their record is kept."));
        }

        rentals.Remove(customer);
        audit.Record(nameof(Customer), customer.Id, "Deleted");
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed class ListCustomersHandler(ICurrentUser currentUser, IRentalRepository rentals)
    : IQueryHandler<ListCustomersQuery, Result<IReadOnlyList<CustomerDto>>>
{
    public async Task<Result<IReadOnlyList<CustomerDto>>> HandleAsync(ListCustomersQuery q, CancellationToken cancellationToken = default)
    {
        var list = await rentals.ListCustomersAsync(currentUser.UserId, cancellationToken);
        return Result<IReadOnlyList<CustomerDto>>.Success(list.Select(CustomerDto.From).ToList());
    }
}

public sealed class GetCustomerHandler(ICurrentUser currentUser, IRentalRepository rentals, IVehicleRepository vehicles)
    : IQueryHandler<GetCustomerQuery, Result<CustomerDetailDto>>
{
    public async Task<Result<CustomerDetailDto>> HandleAsync(GetCustomerQuery q, CancellationToken cancellationToken = default)
    {
        var owner = currentUser.UserId;
        var customer = await rentals.GetCustomerForOwnerAsync(q.CustomerId, owner, cancellationToken);
        if (customer is null)
        {
            return Error.NotFound("Customer");
        }

        var cars = (await vehicles.ListForOwnerAsync(owner, cancellationToken)).ToDictionary(v => v.Id);
        var bookings = (await rentals.ListBookingsForOwnerAsync(owner, customerId: customer.Id, cancellationToken: cancellationToken))
            .Select(b => BookingDto.From(b, cars.GetValueOrDefault(b.VehicleId), customer))
            .ToList();

        return new CustomerDetailDto(
            CustomerDto.From(customer),
            bookings,
            bookings.Sum(b => b.Income),
            bookings.Where(b => b.Status != BookingStatus.Cancelled).Sum(b => Math.Max(0, b.BalanceDue)));
    }
}

// ---- Rental settings (one row per car) ----

public sealed class SetRentalSettingsValidator : AbstractValidator<SetRentalSettingsCommand>
{
    public SetRentalSettingsValidator()
    {
        RuleFor(x => x.DailyRate).InclusiveBetween(500, 500_000).WithMessage("Daily rate must be between Rs 500 and Rs 500,000.");
        RuleFor(x => x.Deposit).InclusiveBetween(0, 5_000_000);
        RuleFor(x => x.MinDays).InclusiveBetween(1, 90);
        RuleFor(x => x.Terms).MaximumLength(4000);
    }
}

public sealed class GetRentalSettingsHandler(ICurrentUser currentUser, IVehicleRepository vehicles, IRentalRepository rentals)
    : IQueryHandler<GetRentalSettingsQuery, Result<RentalSettingsDto?>>
{
    public async Task<Result<RentalSettingsDto?>> HandleAsync(GetRentalSettingsQuery q, CancellationToken cancellationToken = default)
    {
        if (await vehicles.GetForOwnerAsync(q.VehicleId, currentUser.UserId, cancellationToken) is null)
        {
            return Result<RentalSettingsDto?>.Failure(Error.NotFound("Vehicle"));
        }

        var settings = await rentals.GetSettingsAsync(q.VehicleId, cancellationToken);
        return Result<RentalSettingsDto?>.Success(settings is null ? null : RentalSettingsDto.From(settings));
    }
}

/// <summary>Creates the settings the first time, updates them afterwards.</summary>
public sealed class SetRentalSettingsHandler(
    IValidator<SetRentalSettingsCommand> validator,
    ICurrentUser currentUser,
    IVehicleRepository vehicles,
    IRentalRepository rentals,
    IAuditLog audit,
    IUnitOfWork unitOfWork,
    IClock clock) : ICommandHandler<SetRentalSettingsCommand, Result<RentalSettingsDto>>
{
    public async Task<Result<RentalSettingsDto>> HandleAsync(SetRentalSettingsCommand c, CancellationToken cancellationToken = default)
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

        vehicle.EnsureEditable();
        var rate = Domain.Common.Money.Of(c.DailyRate);
        var deposit = Domain.Common.Money.Of(c.Deposit);
        var settings = await rentals.GetSettingsAsync(vehicle.Id, cancellationToken);
        if (settings is null)
        {
            settings = new VehicleRentalSettings(vehicle.Id, rate, deposit, c.MinDays, c.Terms);
            if (!c.IsActive)
            {
                settings.Update(rate, deposit, c.MinDays, c.Terms, isActive: false, clock.UtcNow);
            }

            rentals.Add(settings);
        }
        else
        {
            settings.Update(rate, deposit, c.MinDays, c.Terms, c.IsActive, clock.UtcNow);
        }

        audit.Record(nameof(VehicleRentalSettings), settings.Id, "Saved", vehicle.Id);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return RentalSettingsDto.From(settings);
    }
}
