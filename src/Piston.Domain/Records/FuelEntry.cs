using Piston.Domain.Common;

namespace Piston.Domain.Records;

/// <summary>A fuel fill. Only full-tank fills are used for fuel economy (full-to-full method).</summary>
public sealed class FuelEntry : Entity
{
    private FuelEntry()
    {
    }

    public FuelEntry(
        Guid vehicleId,
        DateOnly date,
        Kilometres odometerKm,
        decimal litres,
        Money totalPrice,
        bool isFullTank,
        string? station = null)
    {
        VehicleId = Guard.NotEmpty(vehicleId, "Vehicle");
        Set(date, odometerKm, litres, totalPrice, isFullTank, station);
    }

    public Guid VehicleId { get; private set; }

    public DateOnly Date { get; private set; }

    public Kilometres OdometerKm { get; private set; }

    public decimal Litres { get; private set; }

    public Money TotalPrice { get; private set; }

    public bool IsFullTank { get; private set; }

    public string? Station { get; private set; }

    public decimal PricePerLitre => decimal.Round(TotalPrice.Amount / Litres, 2);

    public void Update(DateOnly date, Kilometres odometerKm, decimal litres, Money totalPrice, bool isFullTank, string? station, DateTimeOffset now)
    {
        Set(date, odometerKm, litres, totalPrice, isFullTank, station);
        Touch(now);
    }

    private void Set(DateOnly date, Kilometres odometerKm, decimal litres, Money totalPrice, bool isFullTank, string? station)
    {
        if (litres is <= 0 or > 500)
        {
            throw new DomainException("invalid_litres", "Litres must be between 0 and 500.");
        }

        if (totalPrice == Money.Zero)
        {
            throw new DomainException("must_be_positive", "Total price must be greater than zero.");
        }

        Date = date;
        OdometerKm = odometerKm;
        Litres = decimal.Round(litres, 2);
        TotalPrice = totalPrice;
        IsFullTank = isFullTank;
        Station = Guard.Optional(station, "Station", 100);
    }
}
