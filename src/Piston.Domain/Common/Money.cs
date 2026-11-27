using System.Globalization;

namespace Piston.Domain.Common;

/// <summary>
/// An amount of Pakistani rupees (PKR, the only currency in the first release).
/// A value object: two Money values with the same amount are equal. Stored as numeric(14,2).
/// </summary>
public readonly record struct Money : IComparable<Money>
{
    public const string Currency = "PKR";

    public Money(decimal amount)
    {
        if (amount < 0)
        {
            throw new DomainException("negative_money", "An amount of money cannot be negative.");
        }

        Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    }

    public decimal Amount { get; }

    public static Money Zero => new(0);

    public static Money Of(decimal amount) => new(amount);

    public static Money operator +(Money a, Money b) => new(a.Amount + b.Amount);

    /// <summary>Subtraction that may go below zero is a <see cref="decimal"/>, see <see cref="Difference"/>.</summary>
    public static Money operator -(Money a, Money b) => new(a.Amount - b.Amount);

    public static Money operator *(Money a, decimal factor) => new(a.Amount * factor);

    public static bool operator <(Money a, Money b) => a.Amount < b.Amount;

    public static bool operator >(Money a, Money b) => a.Amount > b.Amount;

    public static bool operator <=(Money a, Money b) => a.Amount <= b.Amount;

    public static bool operator >=(Money a, Money b) => a.Amount >= b.Amount;

    /// <summary>a − b as a plain number, which can be negative (used for profit and loss).</summary>
    public static decimal Difference(Money a, Money b) => a.Amount - b.Amount;

    public static Money Sum(IEnumerable<Money> values) => values.Aggregate(Zero, (total, m) => total + m);

    public int CompareTo(Money other) => Amount.CompareTo(other.Amount);

    public override string ToString() => $"{Currency} {Amount.ToString("N0", CultureInfo.InvariantCulture)}";
}
