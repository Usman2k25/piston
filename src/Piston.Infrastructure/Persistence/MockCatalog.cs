using Piston.Domain.Vehicles;

namespace Piston.Infrastructure.Persistence;

public enum CarRole
{
    Rental,
    ForSale,
    InPreparation,
    Sold,
}

/// <summary>One mock car: what it is, what it cost and how it is used. Quick-reference numbers feed the generated manual.</summary>
public sealed record MockCar(
    string Make, string Model, int Year, string Variant, FuelType Fuel, Transmission Gear, string Plate, string Colour,
    int KmNow, string Image, decimal BuyPrice, int BoughtDaysAgo, string BoughtFrom, CarRole Role,
    int Rate, int Deposit, decimal SalePrice, int SoldDaysAgo, string SoldTo,
    string Engine, string OilGrade, string OilLitres, string Tyres, string TyrePsi, int TankLitres, string[] Workshops);

public sealed record MockPerson(string Email, string Name, string City, string Phone, string Cnic, string Licence);

/// <summary>The mock fleet and people (Pakistani cars, names, workshops, shops). Edit here to change the demo data.</summary>
public static class MockCatalog
{
    private static readonly string[] Own = ["Usman Motors Workshop, Johar Town", "Usman Motors Workshop, Johar Town", "Brandreth Road Auto Parts, Lahore"];
    private static readonly string[] Suzuki = ["Pak Suzuki 3S, Ferozepur Road", "Hafeez Autos, Ichhra", "Usman Motors Workshop, Johar Town"];
    private static readonly string[] Toyota = ["Toyota Wahdat Motors, Lahore", "Usman Motors Workshop, Johar Town", "Toyota Shahrah-e-Faisal, Karachi"];
    private static readonly string[] Honda = ["Honda Atlas 3S, Mall Road", "Usman Motors Workshop, Johar Town", "Atlas Honda Service, Gulberg"];

    public static readonly IReadOnlyList<MockCar> Cars =
    [
        new("Suzuki", "Cultus", 2019, "VXL", FuelType.Petrol, Transmission.Manual, "LEC-19-3321", "Silver", 62_400, "cultus", 2_650_000, 210, "Private seller, Lahore", CarRole.Rental,
            7_500, 25_000, 0, 0, "", "998 cc, 3-cylinder", "10W-30 (API SN)", "3.0 L with filter", "165/65 R14", "32", 32, Suzuki),
        new("Toyota", "Corolla", 2018, "Altis 1.6", FuelType.Petrol, Transmission.Automatic, "LEB-18-7741", "Super White", 88_300, "corolla", 4_100_000, 230, "Car dealer, Davis Road", CarRole.Rental,
            11_000, 40_000, 0, 0, "", "1,598 cc, 4-cylinder", "0W-20 / 5W-30 (API SN)", "3.9 L with filter", "205/55 R16", "32", 45, Toyota),
        new("Honda", "City", 2021, "1.5 Aspire", FuelType.Petrol, Transmission.Automatic, "LEF-21-5502", "Modern Steel", 41_200, "city", 4_600_000, 190, "Showroom, Garden Town", CarRole.Rental,
            10_500, 40_000, 0, 0, "", "1,497 cc, i-VTEC", "0W-20 (API SN)", "3.4 L with filter", "185/55 R16", "32", 40, Honda),
        new("Suzuki", "Alto", 2020, "VXR", FuelType.Petrol, Transmission.Manual, "LED-20-1180", "White", 33_900, "alto", 2_100_000, 180, "Private seller, Gulberg", CarRole.Rental,
            5_000, 20_000, 0, 0, "", "658 cc, 3-cylinder", "10W-30 (API SN)", "2.9 L with filter", "145/80 R12", "32", 27, Suzuki),
        new("Suzuki", "Wagon R", 2019, "VXL", FuelType.Petrol, Transmission.Manual, "LEE-19-9034", "Red", 54_700, "wagonr", 2_300_000, 200, "Private seller, Model Town", CarRole.Rental,
            6_000, 20_000, 0, 0, "", "998 cc, 3-cylinder", "10W-30 (API SN)", "3.0 L with filter", "155/65 R14", "32", 32, Suzuki),
        new("Suzuki", "Swift", 2020, "DLX 1.2", FuelType.Petrol, Transmission.Manual, "LEG-20-4417", "Pearl Orange", 38_100, "swift", 3_050_000, 165, "Showroom, Johar Town", CarRole.Rental,
            7_500, 25_000, 0, 0, "", "1,197 cc, 4-cylinder", "0W-20 / 5W-30 (API SN)", "3.7 L with filter", "185/55 R16", "32", 37, Suzuki),
        new("Changan", "Alsvin", 2022, "Lumiere", FuelType.Petrol, Transmission.Automatic, "ICT-22-4410", "Space Blue", 28_600, "alsvin", 3_900_000, 150, "Showroom, Blue Area, Islamabad", CarRole.Rental,
            9_500, 35_000, 0, 0, "", "1,500 cc, 4-cylinder", "5W-30 (API SN)", "4.2 L with filter", "205/55 R16", "32", 52, Own),
        new("Kia", "Sportage", 2021, "Alpha", FuelType.Petrol, Transmission.Automatic, "LEH-21-6677", "Steel Silver", 46_800, "sportage", 6_900_000, 170, "Showroom, DHA Phase 5", CarRole.Rental,
            18_000, 80_000, 0, 0, "", "1,999 cc, 4-cylinder", "5W-30 (API SN)", "4.5 L with filter", "225/60 R17", "32", 62, Own),
        new("Toyota", "Hilux", 2019, "Revo 2.8 GR-S", FuelType.Diesel, Transmission.Automatic, "LEA-19-2025", "Attitude Black", 97_400, "hilux", 9_800_000, 240, "Showroom, Multan Road", CarRole.Rental,
            22_000, 100_000, 0, 0, "", "2,755 cc turbo diesel", "5W-30 diesel (API CJ-4)", "7.1 L with filter", "265/60 R18", "32", 80, Toyota),
        new("Toyota", "Fortuner", 2020, "Legender 2.8", FuelType.Diesel, Transmission.Automatic, "LEG-20-8888", "Pearl White", 71_200, "fortuner", 15_500_000, 220, "Private seller, DHA Lahore", CarRole.Rental,
            28_000, 150_000, 0, 0, "", "2,755 cc turbo diesel", "5W-30 diesel (API CJ-4)", "7.1 L with filter", "265/60 R18", "32", 80, Toyota),
        new("Honda", "Civic", 2017, "Oriel 1.8", FuelType.Petrol, Transmission.Automatic, "LEA-17-4521", "Modern Steel", 99_100, "civic", 3_900_000, 160, "Private seller, Faisalabad", CarRole.ForSale,
            0, 0, 0, 0, "", "1,798 cc, i-VTEC", "0W-20 (API SN)", "3.9 L with filter", "215/55 R16", "32", 47, Honda),
        new("Hyundai", "Tucson", 2021, "AWD Ultimate", FuelType.Petrol, Transmission.Automatic, "LEJ-21-7003", "Polar White", 52_300, "tucson", 7_600_000, 140, "Showroom, Gulberg III", CarRole.ForSale,
            0, 0, 0, 0, "", "1,999 cc, 4-cylinder", "5W-30 (API SN)", "4.6 L with filter", "235/55 R18", "32", 62, Own),
        new("MG", "HS", 2021, "Excite", FuelType.Petrol, Transmission.Automatic, "LEK-21-1010", "Dynamic Red", 52_900, "mghs", 6_100_000, 26, "Auction, Karachi", CarRole.InPreparation,
            0, 0, 0, 0, "", "1,490 cc turbo", "5W-30 (API SN)", "4.0 L with filter", "235/50 R18", "32", 55, Own),
        new("Suzuki", "Mehran", 2012, "VX", FuelType.Petrol, Transmission.Manual, "LEA-12-2208", "White", 118_000, "mehran", 900_000, 200, "Private seller, Sargodha", CarRole.Sold,
            0, 0, 1_180_000, 30, "Rashid Mehmood, Gujranwala", "796 cc, 3-cylinder", "10W-30 (API SN)", "2.7 L with filter", "145/80 R12", "32", 29, Suzuki),
    ];

    public static readonly IReadOnlyList<MockPerson> Customers =
    [
        new("ali.hassan@gmail.com", "Ali Hassan", "Lahore", "0300-4412783", "35202-4412783-5", "LHR-882145"),
        new("fatima.noor@gmail.com", "Fatima Noor", "Islamabad", "0321-5568834", "61101-5568834-2", "ISB-445120"),
        new("hamza.sheikh@gmail.com", "Hamza Sheikh", "Lahore", "0333-7781290", "35201-7781290-1", "LHR-337790"),
        new("ayesha.malik@gmail.com", "Ayesha Malik", "Karachi", "0345-2210967", "42101-2210967-8", "KHI-120934"),
        new("bilal.ahmed@gmail.com", "Bilal Ahmed", "Faisalabad", "0312-9087456", "33100-9087456-3", "FSD-556781"),
    ];

    /// <summary>Walk-in renters the mechanic typed in himself (no login).</summary>
    public static readonly IReadOnlyList<(string Name, string Phone, string Cnic, string Licence)> WalkIns =
    [
        ("Muhammad Imran", "0302-1190456", "35202-1190456-7", "LHR-221908"),
        ("Zeeshan Akram", "0315-6652310", "34101-6652310-9", "GRW-776543"),
        ("Saad Rauf", "0322-8841022", "35201-8841022-4", "LHR-410055"),
    ];

    public static readonly string[] OilBrands = ["Mobil 1", "Shell Helix", "Total Quartz", "PSO Carient", "Castrol GTX", "Zic", "Caltex Havoline"];
    public static readonly string[] FuelStations = ["PSO Johar Town", "Shell DHA Phase 5", "Total Gulberg", "Attock Ferozepur Road", "Caltex Model Town", "PSO Canal Road", "Shell Mall Road"];
    public static readonly string[] Insurers = ["Adamjee Insurance", "EFU General", "Jubilee General", "TPL Insurance", "UBL Insurers"];
}
