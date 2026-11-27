namespace Piston.Domain.Records;

/// <summary>Where an odometer reading came from. Rental readings are created automatically.</summary>
public enum OdometerSource
{
    Manual,
    Fuel,
    Service,
    RentalOut,
    RentalReturn,
}

public enum ServiceType
{
    Maintenance,
    Repair,
    Modification,
    Inspection,
}

public enum ServiceCategory
{
    Engine,
    Oil,
    Transmission,
    Brakes,
    Suspension,
    Steering,
    Electrical,
    AirConditioning,
    Cooling,
    Tyres,
    Body,
    Interior,
    Other,
}

public enum ExpenseCategory
{
    Insurance,
    Registration,
    Tyres,
    Washing,
    Parking,
    Tolls,
    Other,
}

/// <summary>How a timeline entry is backed up: owner typed it, or a document (receipt) is attached.</summary>
public enum EvidenceLevel
{
    OwnerEntered,
    DocumentSupported,
}
