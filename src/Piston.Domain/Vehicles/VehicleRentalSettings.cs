using Piston.Domain.Common;

namespace Piston.Domain.Vehicles;

/// <summary>How a car is rented out (one row per car, created the first time the owner sets it).</summary>
public sealed class VehicleRentalSettings : Entity
{
    private VehicleRentalSettings()
    {
    }

    public VehicleRentalSettings(Guid vehicleId, Money dailyRate, Money deposit, int minDays, string? terms)
    {
        VehicleId = Guard.NotEmpty(vehicleId, "Vehicle");
        Set(dailyRate, deposit, minDays, terms);
        IsActive = true;
    }

    public Guid VehicleId { get; private set; }

    public Money DailyRate { get; private set; }

    public Money Deposit { get; private set; }

    public int MinDays { get; private set; }

    public string? Terms { get; private set; }

    public bool IsActive { get; private set; }

    public void Update(Money dailyRate, Money deposit, int minDays, string? terms, bool isActive, DateTimeOffset now)
    {
        Set(dailyRate, deposit, minDays, terms);
        IsActive = isActive;
        Touch(now);
    }

    private void Set(Money dailyRate, Money deposit, int minDays, string? terms)
    {
        if (dailyRate == Money.Zero)
        {
            throw new DomainException("must_be_positive", "Daily rate must be greater than zero.");
        }

        if (minDays < 1)
        {
            throw new DomainException("invalid_min_days", "Minimum rental is at least one day.");
        }

        DailyRate = dailyRate;
        Deposit = deposit;
        MinDays = minDays;
        Terms = Guard.Optional(terms, "Terms", 4000);
    }
}
