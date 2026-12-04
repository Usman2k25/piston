using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Piston.Application.Jobs;
using Piston.Domain.Common;
using Piston.Domain.Jobs;
using Piston.Domain.Maintenance;
using Piston.Domain.Records;
using Piston.Domain.Rentals;
using Piston.Domain.Users;
using Piston.Domain.Vehicles;
using Piston.Infrastructure.Identity;
using Piston.Infrastructure.Options;

namespace Piston.Infrastructure.Persistence;

/// <summary>
/// Creates a realistic demo account for the viva and for testers (only when <c>Seed:DemoData=true</c>):
/// three cars with about six months of history.
/// <list type="bullet">
/// <item>2018 Honda Civic: bought, serviced, fuelled, then sold at a profit.</item>
/// <item>2017 Toyota Corolla: the rental car, with customers, a closed booking with payments and an upcoming one.</item>
/// <item>2015 Suzuki Cultus: just bought, in preparation (repairs and paint).</item>
/// </list>
/// Dates are relative to today, so the dashboard always looks current. It runs once: if the demo account exists,
/// nothing happens. Records also get IndexRecord jobs, so the AI can search them once the API is running.
/// </summary>
public sealed class DemoDataSeeder(
    PistonDbContext db,
    UserManager<AppUser> users,
    IOptions<SeedOptions> seed,
    TimeProvider time,
    ILogger<DemoDataSeeder> logger)
{
    private static readonly TimeSpan Pakistan = TimeSpan.FromHours(5);

    private readonly List<(Guid VehicleId, string Type, Guid Id)> _indexed = [];
    private DateOnly _today;
    private DateTimeOffset _now;

    /// <returns>True when the demo account was created by this call.</returns>
    public async Task<bool> SeedAsync(CancellationToken cancellationToken = default)
    {
        var options = seed.Value;
        if (!options.DemoData)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.DemoEmail) || string.IsNullOrWhiteSpace(options.DemoPassword))
        {
            logger.LogWarning("Seed:DemoData is on but Seed:DemoEmail/DemoPassword are not set; no demo account created.");
            return false;
        }

        if (await users.FindByEmailAsync(options.DemoEmail) is not null)
        {
            return false;
        }

        _now = time.GetUtcNow();
        _today = DateOnly.FromDateTime(_now.ToOffset(Pakistan).DateTime);

        var owner = new AppUser
        {
            UserName = options.DemoEmail,
            Email = options.DemoEmail,
            EmailConfirmed = true,
            DisplayName = "Ahmed Raza (demo)",
            City = "Islamabad",
            IsReseller = true,
            CreatedAt = _now.AddDays(-200),
        };

        var created = await users.CreateAsync(owner, options.DemoPassword);
        if (!created.Succeeded)
        {
            logger.LogWarning("Demo account not created: {Errors}", string.Join("; ", created.Errors.Select(e => e.Description)));
            return false;
        }

        await users.AddToRoleAsync(owner, Roles.Owner);

        SoldCivic(owner.Id);
        RentalCorolla(owner.Id);
        CultusInPreparation(owner.Id);

        foreach (var (vehicleId, type, id) in _indexed)
        {
            db.ProcessingJobs.Add(new ProcessingJob(
                owner.Id, JobType.IndexRecord, JsonSerializer.Serialize(new IndexRecordPayload(vehicleId, type, id), JobScheduler.Json)));
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Demo account {Email} created with 3 cars.", options.DemoEmail);
        return true;
    }

    // ---- The three cars ----

    private void SoldCivic(Guid ownerId)
    {
        var car = new Vehicle(ownerId, "Honda", "Civic", 2018, FuelType.Petrol, Transmission.Automatic, Kilometres.Of(78_000),
            "1.8 i-VTEC Oriel", "LEA-18-4521", "Taffeta White");
        car.RecordPurchase(Money.Of(4_350_000), Day(-190), "Private seller, Lahore", _now);
        db.Vehicles.Add(car);

        Reading(car, 78_000, Day(-190), OdometerSource.Manual);
        Service(car, Day(-185), 78_150, ServiceType.Maintenance, ServiceCategory.Oil, "Engine oil + oil filter replaced", "ABC Motors, Lahore", 1_500,
            ("Engine oil 0W-20, 4 L", "Honda", 1, 9_200m), ("Oil filter", "Honda", 1, 1_100m));
        Service(car, Day(-160), 78_900, ServiceType.Inspection, ServiceCategory.Brakes, "Brake inspection, front pads replaced", "ABC Motors, Lahore", 2_000,
            ("Front brake pads", "Honda Genuine", 1, 8_500m));

        // Full-to-full fills about 460 km apart: 11.5 to 12.8 km/L.
        foreach (var (offset, km, litres, price) in new[] { (-180, 78_620, 38m, 10_640m), (-150, 79_080, 40m, 11_400m), (-120, 79_520, 36m, 10_440m), (-90, 79_990, 41m, 11_890m), (-60, 80_450, 39m, 11_115m), (-30, 80_930, 40m, 11_200m) })
        {
            Fuel(car, Day(offset), km, litres, price, "PSO Gulberg");
        }

        Service(car, Day(-45), 80_700, ServiceType.Repair, ServiceCategory.Suspension, "Front shock absorbers replaced", "Usman Autos, Lahore", 3_500,
            ("Front shock absorber", "KYB", 2, 14_500m));
        Expense(car, Day(-170), ExpenseCategory.Insurance, 58_000, "Comprehensive insurance, one year");
        Expense(car, Day(-140), ExpenseCategory.Registration, 12_500, "Token tax");
        Expense(car, Day(-50), ExpenseCategory.Tyres, 64_000, "Four new tyres (Yokohama)");
        Expense(car, Day(-20), ExpenseCategory.Washing, 2_500, "Detailing before sale");

        db.MaintenanceSchedules.Add(new MaintenanceSchedule(car.Id, ServiceCategory.Oil, "Engine oil and filter", 5_000, 6, isOwnerConfirmed: true));

        // Sold last: a sold car takes no more records.
        car.RecordSale(Money.Of(5_050_000), Day(-12), "Bilal Khan, Islamabad", _now);
    }

    private void RentalCorolla(Guid ownerId)
    {
        var car = new Vehicle(ownerId, "Toyota", "Corolla", 2017, FuelType.Petrol, Transmission.Manual, Kilometres.Of(96_500),
            "GLi 1.3", "ICT-17-0782", "Silver");
        car.RecordPurchase(Money.Of(3_100_000), Day(-200), "Car dealer, Rawalpindi", _now);
        db.Vehicles.Add(car);
        db.VehicleRentalSettings.Add(new VehicleRentalSettings(car.Id, Money.Of(6_000), Money.Of(20_000), 2,
            "Fuel returned at the same level. No smoking. Driver's licence and CNIC copy required."));

        Reading(car, 96_500, Day(-200), OdometerSource.Manual);
        Service(car, Day(-175), 97_150, ServiceType.Maintenance, ServiceCategory.Oil, "Engine oil + oil filter + air filter", "Toyota Rawal Motors", 1_800,
            ("Engine oil 10W-30, 3.5 L", "Toyota", 1, 6_300m), ("Oil filter", "Toyota", 1, 850m), ("Air filter", "Toyota", 1, 1_600m));
        Service(car, Day(-110), 98_000, ServiceType.Repair, ServiceCategory.Cooling, "Radiator flushed and coolant replaced", "Toyota Rawal Motors", 2_500,
            ("Coolant 4 L", "Toyota", 1, 4_200m));
        Service(car, Day(-15), 99_300, ServiceType.Maintenance, ServiceCategory.Oil, "Engine oil + oil filter", "Toyota Rawal Motors", 1_500,
            ("Engine oil 10W-30, 3.5 L", "Toyota", 1, 6_500m), ("Oil filter", "Toyota", 1, 900m));

        foreach (var (offset, km, litres, price) in new[] { (-190, 96_930, 35m, 9_800m), (-160, 97_370, 34m, 9_690m), (-130, 97_800, 36m, 10_440m), (-100, 98_240, 35m, 10_150m), (-70, 98_690, 37m, 10_545m), (-25, 99_140, 35m, 9_975m), (-5, 99_580, 34m, 9_520m) })
        {
            Fuel(car, Day(offset), km, litres, price, "Shell F-10");
        }

        Expense(car, Day(-190), ExpenseCategory.Insurance, 42_000, "Comprehensive insurance, one year");
        Expense(car, Day(-80), ExpenseCategory.Washing, 1_500, "Wash after rental");

        db.MaintenanceSchedules.Add(new MaintenanceSchedule(car.Id, ServiceCategory.Oil, "Engine oil and filter", 5_000, 6, isOwnerConfirmed: true));
        db.MaintenanceSchedules.Add(new MaintenanceSchedule(car.Id, ServiceCategory.Brakes, "Brake inspection", 10_000, 12, isOwnerConfirmed: true));
        db.MaintenanceSchedules.Add(new MaintenanceSchedule(car.Id, ServiceCategory.Cooling, "Coolant replacement", 40_000, 24, isOwnerConfirmed: false));

        var sana = new Customer(ownerId, "Sana Malik", "0300-5551234", "61101-0000000-0", "ISB-778812", "Repeat customer");
        var hamza = new Customer(ownerId, "Hamza Tariq", "0321-5559876", licenceNo: "RWP-554210");
        db.Customers.AddRange(sana, hamza);

        // A finished rental: confirmed, checked out, returned with an extra charge, paid, deposit refunded, closed.
        var done = new RentalBooking(car.Id, sana.Id, Day(-40), Day(-35), Money.Of(6_000), Money.Of(20_000));
        done.Confirm(_now);
        done.CheckOut(Kilometres.Of(98_800), 80, "Clean, no scratches", _now);
        Reading(car, 98_800, Day(-40), OdometerSource.RentalOut);
        done.Return(Kilometres.Of(99_050), 60, "Small scratch on rear bumper", Money.Of(3_000), _now);
        Reading(car, 99_050, Day(-35), OdometerSource.RentalReturn);
        done.AddPayment(Day(-40), Money.Of(20_000), PaymentMethod.Cash, PaymentKind.Deposit, null, _now);
        done.AddPayment(Day(-35), Money.Of(30_000), PaymentMethod.BankTransfer, PaymentKind.Rent, "IBFT 44812", _now);
        done.AddPayment(Day(-35), Money.Of(3_000), PaymentMethod.Cash, PaymentKind.Extra, "Bumper touch-up", _now);
        done.AddPayment(Day(-35), Money.Of(20_000), PaymentMethod.Cash, PaymentKind.Refund, "Deposit returned", _now);
        done.Close(_now);

        // An upcoming rental (blocks the calendar) and a request still waiting.
        var upcoming = new RentalBooking(car.Id, hamza.Id, Day(5), Day(8), Money.Of(6_000), Money.Of(20_000));
        upcoming.Confirm(_now);
        upcoming.AddPayment(_today, Money.Of(20_000), PaymentMethod.BankTransfer, PaymentKind.Deposit, "IBFT 45120", _now);
        var request = new RentalBooking(car.Id, sana.Id, Day(15), Day(17), Money.Of(6_000), Money.Of(20_000));
        db.RentalBookings.AddRange(done, upcoming, request);

        car.ChangeStatus(VehicleStatus.AvailableForRent, _now);
    }

    private void CultusInPreparation(Guid ownerId)
    {
        var car = new Vehicle(ownerId, "Suzuki", "Cultus", 2015, FuelType.Petrol, Transmission.Manual, Kilometres.Of(121_000),
            "VXR", "RIA-15-3390", "Graphite Grey");
        car.RecordPurchase(Money.Of(1_450_000), Day(-21), "Auction, Islamabad", _now);
        db.Vehicles.Add(car);

        Reading(car, 121_000, Day(-21), OdometerSource.Manual);
        Service(car, Day(-18), 121_040, ServiceType.Repair, ServiceCategory.Suspension, "Rear shocks and bushes replaced", "Rehman Autos, I-9", 4_000,
            ("Rear shock absorber", "Atsuki", 2, 6_500m), ("Suspension bush kit", null, 1, 3_200m));
        Service(car, Day(-10), 121_060, ServiceType.Repair, ServiceCategory.Body, "Bonnet and front bumper repainted", "Rehman Autos, I-9", 18_000);
        Service(car, Day(-8), 121_080, ServiceType.Maintenance, ServiceCategory.Oil, "Engine oil + oil filter", "Rehman Autos, I-9", 800,
            ("Engine oil 10W-40, 3 L", "Shell", 1, 4_600m), ("Oil filter", "Suzuki", 1, 650m));
        Fuel(car, Day(-6), 121_090, 20m, 5_600m, "Total I-8");
        Expense(car, Day(-19), ExpenseCategory.Registration, 6_500, "Transfer fee");
        Expense(car, Day(-4), ExpenseCategory.Washing, 2_000, "Interior cleaning");

        car.ChangeStatus(VehicleStatus.InPreparation, _now);
    }

    // ---- Small helpers: each record also gets its odometer reading (like the real handlers do) ----

    private DateOnly Day(int offset) => _today.AddDays(offset);

    private static DateTimeOffset Noon(DateOnly day) => new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), Pakistan).ToUniversalTime();

    private void Reading(Vehicle car, int km, DateOnly day, OdometerSource source)
    {
        var previous = db.OdometerReadings.Local
            .Where(r => r.VehicleId == car.Id && r.RecordedAt <= Noon(day))
            .MaxBy(r => r.RecordedAt)?.ReadingKm;
        db.OdometerReadings.Add(OdometerReading.Record(car.Id, Kilometres.Of(km), Noon(day), source, previous));
        car.ApplyOdometer(Kilometres.Of(km), _now);
    }

    private void Fuel(Vehicle car, DateOnly day, int km, decimal litres, decimal price, string station)
    {
        var entry = new FuelEntry(car.Id, day, Kilometres.Of(km), litres, Money.Of(price), isFullTank: true, station);
        db.FuelEntries.Add(entry);
        Reading(car, km, day, OdometerSource.Fuel);
        _indexed.Add((car.Id, nameof(FuelEntry), entry.Id));
    }

    private void Service(
        Vehicle car, DateOnly day, int km, ServiceType type, ServiceCategory category, string title, string workshop, decimal labour,
        params (string Part, string? Brand, decimal Quantity, decimal UnitCost)[] items)
    {
        var record = new ServiceRecord(car.Id, day, Kilometres.Of(km), type, category, title, Money.Of(labour), workshop: workshop);
        foreach (var item in items)
        {
            record.AddItem(item.Part, item.Quantity, Money.Of(item.UnitCost), item.Brand);
        }

        db.ServiceRecords.Add(record);
        Reading(car, km, day, OdometerSource.Service);
        _indexed.Add((car.Id, nameof(ServiceRecord), record.Id));
    }

    private void Expense(Vehicle car, DateOnly day, ExpenseCategory category, decimal amount, string description)
    {
        var expense = new Domain.Records.Expense(car.Id, day, category, Money.Of(amount), description);
        db.Expenses.Add(expense);
        _indexed.Add((car.Id, nameof(Domain.Records.Expense), expense.Id));
    }
}
