namespace Piston.Domain.Common;

/// <summary>A non-negative distance or odometer value in whole kilometres. Stored as an integer.</summary>
public readonly record struct Kilometres : IComparable<Kilometres>
{
    public const int Max = 5_000_000;

    public Kilometres(int value)
    {
        if (value is < 0 or > Max)
        {
            throw new DomainException("invalid_kilometres", $"Kilometres must be between 0 and {Max:N0}.");
        }

        Value = value;
    }

    public int Value { get; }

    public static Kilometres Zero => new(0);

    public static Kilometres Of(int value) => new(value);

    public static bool operator <(Kilometres a, Kilometres b) => a.Value < b.Value;

    public static bool operator >(Kilometres a, Kilometres b) => a.Value > b.Value;

    public static bool operator <=(Kilometres a, Kilometres b) => a.Value <= b.Value;

    public static bool operator >=(Kilometres a, Kilometres b) => a.Value >= b.Value;

    /// <summary>Distance driven between two odometer readings (negative if the second is lower).</summary>
    public static int Between(Kilometres from, Kilometres to) => to.Value - from.Value;

    public int CompareTo(Kilometres other) => Value.CompareTo(other.Value);

    public override string ToString() => $"{Value:N0} km";
}
