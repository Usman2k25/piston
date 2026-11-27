namespace Piston.Domain.Vehicles;

public enum VehicleStatus
{
    Owned,
    InPreparation,
    ForSale,
    AvailableForRent,
    Rented,
    Sold,
}

public enum FuelType
{
    Petrol,
    Diesel,
    Hybrid,
    Electric,
    Cng,
}

public enum Transmission
{
    Manual,
    Automatic,
}
