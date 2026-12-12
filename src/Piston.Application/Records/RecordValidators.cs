using FluentValidation;
using Piston.Application.Common;
using Piston.Domain.Common;
using Piston.Domain.Vehicles;

namespace Piston.Application.Records;

// Input checks (shape and ranges). Business rules (sold car, rollback flag) live in the Domain.

internal static class RecordRules
{
    public static void ValidDate<T>(this AbstractValidator<T> v, System.Linq.Expressions.Expression<Func<T, DateOnly>> date, IClock clock) =>
        v.RuleFor(date)
            .LessThanOrEqualTo(clock.Today).WithMessage("The date cannot be in the future.")
            .GreaterThanOrEqualTo(new DateOnly(Vehicle.OldestYear, 1, 1)).WithMessage("The date is too far in the past.");
}

public sealed class AddOdometerReadingValidator : AbstractValidator<AddOdometerReadingCommand>
{
    public AddOdometerReadingValidator(IClock clock)
    {
        RuleFor(x => x.ReadingKm).InclusiveBetween(0, Kilometres.Max);
        RuleFor(x => x.Date).LessThanOrEqualTo(clock.Today).When(x => x.Date is not null)
            .WithMessage("The date cannot be in the future.");
    }
}

public sealed class UpdateOdometerReadingValidator : AbstractValidator<UpdateOdometerReadingCommand>
{
    public UpdateOdometerReadingValidator(IClock clock)
    {
        RuleFor(x => x.ReadingKm).InclusiveBetween(0, Kilometres.Max);
        RuleFor(x => x.Date).LessThanOrEqualTo(clock.Today).When(x => x.Date is not null)
            .WithMessage("The date cannot be in the future.");
    }
}

public abstract class FuelFieldsValidator<T> : AbstractValidator<T>
    where T : IFuelFields
{
    protected FuelFieldsValidator(IClock clock)
    {
        this.ValidDate(x => x.Date, clock);
        RuleFor(x => x.OdometerKm).InclusiveBetween(0, Kilometres.Max);
        RuleFor(x => x.Litres).GreaterThan(0).LessThanOrEqualTo(500);
        RuleFor(x => x.TotalPrice).GreaterThan(0).LessThanOrEqualTo(1_000_000).WithMessage("Fuel cost looks too high.");
        RuleFor(x => x.Station).MaximumLength(100);
    }
}

public sealed class AddFuelEntryValidator(IClock clock) : FuelFieldsValidator<AddFuelEntryCommand>(clock);

public sealed class UpdateFuelEntryValidator(IClock clock) : FuelFieldsValidator<UpdateFuelEntryCommand>(clock);

public abstract class ServiceFieldsValidator<T> : AbstractValidator<T>
    where T : IServiceFields
{
    protected ServiceFieldsValidator(IClock clock)
    {
        this.ValidDate(x => x.Date, clock);
        RuleFor(x => x.OdometerKm).InclusiveBetween(0, Kilometres.Max);
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Title).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.Workshop).MaximumLength(120);
        RuleFor(x => x.LabourCost).InclusiveBetween(0, 10_000_000);
        RuleFor(x => x.Items).NotNull().Must(items => items.Count <= 50).WithMessage("At most 50 part lines.");
        RuleForEach(x => x.Items).ChildRules(item =>
        {
            item.RuleFor(i => i.PartName).NotEmpty().MaximumLength(120);
            item.RuleFor(i => i.Brand).MaximumLength(60);
            item.RuleFor(i => i.Quantity).GreaterThan(0).LessThanOrEqualTo(1000);
            item.RuleFor(i => i.UnitCost).InclusiveBetween(0, 10_000_000);
        });
    }
}

public sealed class AddServiceRecordValidator(IClock clock) : ServiceFieldsValidator<AddServiceRecordCommand>(clock);

public sealed class UpdateServiceRecordValidator(IClock clock) : ServiceFieldsValidator<UpdateServiceRecordCommand>(clock);

public abstract class ExpenseFieldsValidator<T> : AbstractValidator<T>
    where T : IExpenseFields
{
    protected ExpenseFieldsValidator(IClock clock)
    {
        this.ValidDate(x => x.Date, clock);
        RuleFor(x => x.Category).IsInEnum();
        RuleFor(x => x.Amount).GreaterThan(0).LessThanOrEqualTo(500_000_000);
        RuleFor(x => x.Description).MaximumLength(500);
    }
}

public sealed class AddExpenseValidator(IClock clock) : ExpenseFieldsValidator<AddExpenseCommand>(clock);

public sealed class UpdateExpenseValidator(IClock clock) : ExpenseFieldsValidator<UpdateExpenseCommand>(clock);
