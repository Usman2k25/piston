using Piston.Domain.Common;

namespace Piston.Domain.Vehicles;

/// <summary>
/// The aggregate everything hangs off: one car with its profile, status, purchase and sale.
/// State changes go through methods so the rules (cannot sell twice, cannot rent a sold car,
/// odometer never goes backwards) live here and nowhere else.
/// </summary>
public sealed class Vehicle : Entity, IOwned
{
    public const int OldestYear = 1950;

    private Vehicle()
    {
        Make = null!;
        Model = null!;
    }

    public Vehicle(
        Guid ownerId,
        string make,
        string model,
        int year,
        FuelType fuelType,
        Transmission transmission,
        Kilometres currentOdometer,
        string? variant = null,
        string? registrationNo = null,
        string? colour = null)
    {
        OwnerId = Guard.NotEmpty(ownerId, "Owner");
        Make = null!;
        Model = null!;
        SetDetails(make, model, year, fuelType, transmission, variant, registrationNo, colour);
        CurrentOdometerKm = currentOdometer;
        Status = VehicleStatus.Owned;
    }

    public Guid OwnerId { get; private set; }

    public string Make { get; private set; }

    public string Model { get; private set; }

    public int Year { get; private set; }

    public string? Variant { get; private set; }

    /// <summary>Pakistani plate, e.g. "LEA-21-1234". Stored upper-case.</summary>
    public string? RegistrationNo { get; private set; }

    public FuelType FuelType { get; private set; }

    public Transmission Transmission { get; private set; }

    public string? Colour { get; private set; }

    public Kilometres CurrentOdometerKm { get; private set; }

    public VehicleStatus Status { get; private set; }

    /// <summary>Key of the photo in Supabase Storage (not a URL; URLs are signed on demand).</summary>
    public string? PhotoKey { get; private set; }

    public Money? PurchasePrice { get; private set; }

    public DateOnly? PurchaseDate { get; private set; }

    public string? PurchasedFrom { get; private set; }

    public Money? SalePrice { get; private set; }

    public DateOnly? SaleDate { get; private set; }

    public string? SoldTo { get; private set; }

    public bool IsSold => Status == VehicleStatus.Sold;

    public string DisplayName => $"{Year} {Make} {Model}{(Variant is null ? string.Empty : " " + Variant)}";

    public void UpdateDetails(
        string make,
        string model,
        int year,
        FuelType fuelType,
        Transmission transmission,
        string? variant,
        string? registrationNo,
        string? colour,
        DateTimeOffset now)
    {
        EnsureNotSold();
        SetDetails(make, model, year, fuelType, transmission, variant, registrationNo, colour);
        Touch(now);
    }

    public void SetPhoto(string? photoKey, DateTimeOffset now)
    {
        PhotoKey = Guard.Optional(photoKey, "Photo key", 500);
        Touch(now);
    }

    public void RecordPurchase(Money price, DateOnly date, string? purchasedFrom, DateTimeOffset now)
    {
        if (SaleDate is { } sold && date > sold)
        {
            throw new DomainException("purchase_after_sale", "The purchase date cannot be after the sale date.");
        }

        PurchasePrice = price;
        PurchaseDate = date;
        PurchasedFrom = Guard.Optional(purchasedFrom, "Purchased from");
        Touch(now);
    }

    /// <summary>Marks the car sold. A sold car is history: it cannot be edited, rented or sold again.</summary>
    public void RecordSale(Money price, DateOnly date, string? soldTo, DateTimeOffset now)
    {
        EnsureNotSold();
        if (Status == VehicleStatus.Rented)
        {
            throw new DomainException("vehicle_rented", "A car that is out on rent cannot be sold. Return it first.");
        }

        if (PurchaseDate is { } bought && date < bought)
        {
            throw new DomainException("sale_before_purchase", "The sale date cannot be before the purchase date.");
        }

        SalePrice = price;
        SaleDate = date;
        SoldTo = Guard.Optional(soldTo, "Sold to");
        Status = VehicleStatus.Sold;
        Touch(now);
    }

    /// <summary>
    /// Owner-chosen status. <see cref="VehicleStatus.Sold"/> needs <see cref="RecordSale"/> and
    /// <see cref="VehicleStatus.Rented"/> is set only by a booking check-out.
    /// </summary>
    public void ChangeStatus(VehicleStatus newStatus, DateTimeOffset now)
    {
        EnsureNotSold();
        switch (newStatus)
        {
            case VehicleStatus.Sold:
                throw new DomainException("use_record_sale", "Record a sale to mark the car as sold.");
            case VehicleStatus.Rented:
                throw new DomainException("use_check_out", "A car becomes Rented when a booking is checked out.");
        }

        if (Status == VehicleStatus.Rented)
        {
            throw new DomainException("vehicle_rented", "The car is out on rent. Return the booking first.");
        }

        Status = newStatus;
        Touch(now);
    }

    /// <summary>Called by the booking check-out.</summary>
    public void MarkRentedOut(DateTimeOffset now)
    {
        EnsureNotSold();
        Status = VehicleStatus.Rented;
        Touch(now);
    }

    /// <summary>Called by the booking return: the car is available for the next renter.</summary>
    public void MarkReturnedFromRent(DateTimeOffset now)
    {
        if (Status == VehicleStatus.Rented)
        {
            Status = VehicleStatus.AvailableForRent;
            Touch(now);
        }
    }

    /// <summary>
    /// Moves the current odometer forward. A lower reading never lowers it (the reading itself is
    /// flagged instead). Returns false when the reading was lower than the current value.
    /// </summary>
    public bool ApplyOdometer(Kilometres reading, DateTimeOffset now)
    {
        if (reading < CurrentOdometerKm)
        {
            return false;
        }

        CurrentOdometerKm = reading;
        Touch(now);
        return true;
    }

    /// <summary>
    /// Sets the odometer to the highest reading left after one was corrected or deleted. Unlike
    /// <see cref="ApplyOdometer"/> this may lower it, because the higher value was the mistake.
    /// </summary>
    public void ResetOdometer(Kilometres highestReading, DateTimeOffset now)
    {
        if (CurrentOdometerKm != highestReading)
        {
            CurrentOdometerKm = highestReading;
            Touch(now);
        }
    }

    private void SetDetails(
        string make,
        string model,
        int year,
        FuelType fuelType,
        Transmission transmission,
        string? variant,
        string? registrationNo,
        string? colour)
    {
        if (year < OldestYear || year > 2100)
        {
            throw new DomainException("invalid_year", $"Year must be {OldestYear} or later.");
        }

        Make = Guard.Required(make, "Make", 60);
        Model = Guard.Required(model, "Model", 60);
        Year = year;
        FuelType = fuelType;
        Transmission = transmission;
        Variant = Guard.Optional(variant, "Variant", 60);
        RegistrationNo = Guard.Optional(registrationNo, "Registration number", 20)?.ToUpperInvariant();
        Colour = Guard.Optional(colour, "Colour", 40);
    }

    /// <summary>
    /// Records (fuel, services, expenses, readings, documents) can be added only while the car is
    /// still owned. A sold car's history is frozen, which keeps the passport and profit honest.
    /// </summary>
    public void EnsureEditable() => EnsureNotSold();

    private void EnsureNotSold()
    {
        if (IsSold)
        {
            throw new DomainException("vehicle_sold", "This car has been sold; its history is read-only.");
        }
    }
}
