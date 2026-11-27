using Piston.Domain.Common;

namespace Piston.Domain.Records;

/// <summary>Any other running cost: insurance, token tax/registration, tyres, washing, parking...</summary>
public sealed class Expense : Entity
{
    private Expense()
    {
    }

    public Expense(Guid vehicleId, DateOnly date, ExpenseCategory category, Money amount, string? description = null)
    {
        VehicleId = Guard.NotEmpty(vehicleId, "Vehicle");
        Set(date, category, amount, description);
    }

    public Guid VehicleId { get; private set; }

    public DateOnly Date { get; private set; }

    public ExpenseCategory Category { get; private set; }

    public Money Amount { get; private set; }

    public string? Description { get; private set; }

    public void Update(DateOnly date, ExpenseCategory category, Money amount, string? description, DateTimeOffset now)
    {
        Set(date, category, amount, description);
        Touch(now);
    }

    private void Set(DateOnly date, ExpenseCategory category, Money amount, string? description)
    {
        if (amount == Money.Zero)
        {
            throw new DomainException("must_be_positive", "Amount must be greater than zero.");
        }

        Date = date;
        Category = category;
        Amount = amount;
        Description = Guard.Optional(description, "Description", 500);
    }
}
