using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Piston.Application.Common;
using Piston.Application.Jobs;
using Piston.Application.Rentals;
using Piston.Domain.Common;
using Piston.Domain.Documents;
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
/// Fills the app with a believable Pakistani workshop for testing (only when <c>Seed:DemoData=true</c>):
/// the mechanic Usman (usman@gmail.com), five customer logins, 14 cars with photos, service history, fuel,
/// expenses, invoices, receipts, manuals, rentals, payments and ledgers. Dates are relative to today.
/// Runs once: if the mechanic account exists nothing happens. <c>Seed:ResetMock=true</c> deletes it and starts again.
/// </summary>
public sealed class MockDataSeeder(
    PistonDbContext db,
    UserManager<AppUser> users,
    IPasswordHasher<AppUser> hasher,
    IOptions<SeedOptions> seed,
    IFileStorage storage,
    IPdfGenerator pdf,
    TimeProvider time,
    ILogger<MockDataSeeder> logger)
{
    public const string OwnerEmail = "usman@gmail.com";
    public const string Password = "111111";

    private static readonly TimeSpan Pakistan = TimeSpan.FromHours(5);
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly List<(string Key, byte[] Bytes, string ContentType)> _uploads = [];
    private readonly List<(Guid VehicleId, string Type, Guid Id)> _indexed = [];
    private DateOnly _today;
    private DateTimeOffset _now;
    private Guid _ownerId;
    private bool _storageOk;

    public async Task<bool> SeedAsync(CancellationToken ct = default)
    {
        if (!seed.Value.DemoData)
        {
            return false;
        }

        var existing = await users.FindByEmailAsync(OwnerEmail);
        var incomplete = existing is not null && !await db.Vehicles.AnyAsync(v => v.OwnerId == existing.Id, ct);
        if (seed.Value.ResetMock || incomplete)
        {
            foreach (var email in MockCatalog.Customers.Select(c => c.Email).Append(OwnerEmail))
            {
                if (await users.FindByEmailAsync(email) is { } old)
                {
                    var ownerId = old.Id;
                    await db.RentalBookings.Where(b => db.Vehicles.Any(v => v.Id == b.VehicleId && v.OwnerId == ownerId)).ExecuteDeleteAsync(ct);
                    await users.DeleteAsync(old);
                }
            }
        }
        else if (existing is not null)
        {
            return false;
        }

        _now = time.GetUtcNow();
        _today = DateOnly.FromDateTime(_now.ToOffset(Pakistan).DateTime);
        _storageOk = await ProbeStorageAsync(ct);

        var owner = await CreateUserAsync(OwnerEmail, "Muhammad Usman", "Lahore", "0300-1234567", Roles.Owner, true, "35202-1234567-1", "LHR-100200", 400);
        _ownerId = owner.Id;

        var portalCustomers = new List<(AppUser User, Customer Record)>();
        foreach (var p in MockCatalog.Customers)
        {
            var user = await CreateUserAsync(p.Email, p.Name, p.City, p.Phone, Roles.Customer, false, p.Cnic, p.Licence, 90);
            var record = new Customer(_ownerId, p.Name, p.Phone, p.Cnic, p.Licence, "Registered customer", user.Id);
            db.Customers.Add(record);
            portalCustomers.Add((user, record));
        }

        var walkIns = MockCatalog.WalkIns.Select(w => new Customer(_ownerId, w.Name, w.Phone, w.Cnic, w.Licence, "Walk-in customer")).ToList();
        db.Customers.AddRange(walkIns);
        var everyone = portalCustomers.Select(c => c.Record).Concat(walkIns).ToList();
        var portalIds = portalCustomers.Select(c => c.Record.Id).ToHashSet();

        for (var i = 0; i < MockCatalog.Cars.Count; i++)
        {
            BuildCar(i, MockCatalog.Cars[i], everyone, portalIds);
        }

        foreach (var (vehicleId, type, id) in _indexed)
        {
            db.ProcessingJobs.Add(new ProcessingJob(
                _ownerId, JobType.IndexRecord, JsonSerializer.Serialize(new IndexRecordPayload(vehicleId, type, id), JobScheduler.Json)));
        }

        await UploadAllAsync(ct);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Mock data created: {Email} with {Cars} cars, {Files} files.", OwnerEmail, MockCatalog.Cars.Count, _uploads.Count);
        return true;
    }

    // ---- Accounts ----

    private async Task<AppUser> CreateUserAsync(string email, string name, string city, string phone, string role, bool reseller, string cnic, string licence, int daysAgo)
    {
        var user = new AppUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true,
            DisplayName = name,
            City = city,
            Phone = phone,
            Cnic = cnic,
            LicenceNo = licence,
            IsReseller = reseller,
            CreatedAt = _now.AddDays(-daysAgo),
        };
        user.PasswordHash = hasher.HashPassword(user, Password);
        var created = await users.CreateAsync(user);
        if (!created.Succeeded)
        {
            throw new InvalidOperationException("Mock account failed: " + string.Join("; ", created.Errors.Select(e => e.Description)));
        }

        await users.AddToRoleAsync(user, role);
        return user;
    }

    // ---- One car with everything that belongs to it ----

    private void BuildCar(int index, MockCar spec, IReadOnlyList<Customer> everyone, ISet<Guid> portalIds)
    {
        var rng = new Random(1000 + index);
        var sold = spec.Role == CarRole.Sold;
        var startOff = -spec.BoughtDaysAgo;
        var endOff = sold ? -spec.SoldDaysAgo : 0;
        var perDay = 28 + (index * 7) % 22 + (spec.Role == CarRole.Rental ? 22 : 0);
        var startKm = Math.Max(1_000, spec.KmNow - (endOff - startOff) * perDay);
        var kmPerDay = (double)(spec.KmNow - startKm) / Math.Max(1, endOff - startOff);
        int KmAt(int off) => startKm + (int)(kmPerDay * (Math.Clamp(off, startOff, endOff) - startOff));
        int OffAtKm(int km) => startOff + (int)((km - startKm) / Math.Max(0.1, kmPerDay));

        var car = new Vehicle(_ownerId, spec.Make, spec.Model, spec.Year, spec.Fuel, spec.Gear, Kilometres.Of(startKm), spec.Variant, spec.Plate, spec.Colour);
        car.RecordPurchase(Money.Of(spec.BuyPrice), Day(startOff), spec.BoughtFrom, _now);
        db.Vehicles.Add(car);
        Reading(car, startKm, Day(startOff), OdometerSource.Manual);

        if (_storageOk && ImageBytes(spec.Image) is { } photo)
        {
            var key = $"{_ownerId}/{car.Id}/photo-{Guid.NewGuid():N}.jpg";
            _uploads.Add((key, photo, "image/jpeg"));
            car.SetPhoto(key, _now);
        }

        var chassis = $"{spec.Make[..2].ToUpperInvariant()}{spec.Year % 100}{rng.Next(10000000, 99999999)}{rng.Next(100, 999)}";
        var engineNo = $"{spec.Model[..2].ToUpperInvariant()}{rng.Next(1000000, 9999999)}";

        AddDoc(car, DocumentType.RegistrationPaper, $"Registration-{spec.Plate}.pdf", RegistrationPaper(spec, chassis, engineNo));
        AddDoc(car, DocumentType.InsurancePolicy, $"Insurance-policy-{spec.Plate}.pdf", InsurancePolicy(spec, chassis, rng, startOff));
        AddDoc(car, DocumentType.Other, $"{spec.Make}-{spec.Model}-{spec.Year}-owners-manual-quick-reference.pdf", Manual(spec));
        AddDoc(car, DocumentType.Other, $"{spec.Make}-{spec.Model}-service-schedule.pdf", ServiceSchedule(spec));

        // ---- Service history ----
        var oilKm = startKm + 700;
        var oilNo = 0;
        while (oilKm < spec.KmNow - 300)
        {
            var off = Math.Min(endOff, OffAtKm(oilKm));
            var litres = decimal.Parse(spec.OilLitres.Split(' ')[0], Inv);
            var brand = MockCatalog.OilBrands[(index + oilNo) % MockCatalog.OilBrands.Length];
            var perLitre = spec.Fuel == FuelType.Diesel ? 2_350m : 1_650m + rng.Next(0, 6) * 100;
            Service(car, spec, Day(off), KmAt(off), ServiceType.Maintenance, ServiceCategory.Oil, "Engine oil and oil filter changed", Workshop(spec, rng), 800 + rng.Next(0, 8) * 100,
                ($"{brand} {spec.OilGrade.Split(' ')[0]} engine oil", brand, litres, perLitre),
                ("Oil filter", $"{spec.Make} Genuine", 1, 650m + rng.Next(0, 9) * 100));
            oilKm += 5_000;
            oilNo++;
        }

        var span = endOff - startOff;
        int At(double f) => startOff + (int)(span * f);
        var brakeBrand = index % 2 == 0 ? $"{spec.Make} Genuine" : "Brembo";

        if (span > 60)
        {
            Service(car, spec, Day(At(0.2)), KmAt(At(0.2)), ServiceType.Maintenance, ServiceCategory.Engine, "Air filter and cabin (AC) filter replaced", Workshop(spec, rng), 700,
                ("Air filter", $"{spec.Make} Genuine", 1, 1_100m + rng.Next(0, 10) * 100), ("Cabin (AC) filter", "Denso", 1, 1_200m + rng.Next(0, 12) * 100));
            Service(car, spec, Day(At(0.45)), KmAt(At(0.45)), ServiceType.Maintenance, ServiceCategory.Brakes, "Front brake pads replaced, discs skimmed", Workshop(spec, rng), 1_800 + rng.Next(0, 8) * 100,
                ("Front brake pads (set)", brakeBrand, 1, 5_500m + rng.Next(0, 10) * 600), ("Brake cleaner", "Bosch", 1, 650m));
        }

        if (span > 100 && index % 3 != 0)
        {
            Service(car, spec, Day(At(0.3)), KmAt(At(0.3)), ServiceType.Maintenance, ServiceCategory.AirConditioning, "AC gas refill and compressor check", Workshop(spec, rng), 1_500,
                ("R134a refrigerant", "Dupont", 1, 3_500m));
        }

        if (span > 100 && index % 2 == 0)
        {
            Service(car, spec, Day(At(0.6)), KmAt(At(0.6)), ServiceType.Maintenance, ServiceCategory.Electrical, "Battery replaced", Workshop(spec, rng), 500,
                ("Battery 12V 45Ah", new[] { "Exide", "Phoenix", "AGS" }[index % 3], 1, 13_500m + rng.Next(0, 7) * 1_000));
        }

        if (span > 120 && spec.KmNow > 45_000)
        {
            Service(car, spec, Day(At(0.7)), KmAt(At(0.7)), ServiceType.Maintenance, ServiceCategory.Tyres, "Four new tyres, balancing and alignment", Workshop(spec, rng), 3_000,
                ($"Tyre {spec.Tyres}", new[] { "Yokohama", "General Tire", "Dunlop", "Bridgestone" }[index % 4], 4, spec.BuyPrice > 5_000_000 ? 31_000m : 14_500m + rng.Next(0, 6) * 800));
        }

        if (span > 100 && spec.Fuel == FuelType.Petrol && index % 2 == 1)
        {
            Service(car, spec, Day(At(0.82)), KmAt(At(0.82)), ServiceType.Maintenance, ServiceCategory.Engine, "Spark plugs replaced", Workshop(spec, rng), 1_200,
                ("Spark plug", "NGK", 4, 950m + rng.Next(0, 6) * 150));
        }

        if (spec.KmNow > 70_000 && span > 100)
        {
            Service(car, spec, Day(At(0.55)), KmAt(At(0.55)), ServiceType.Repair, ServiceCategory.Suspension, "Front shock absorbers replaced", Workshop(spec, rng), 3_500,
                ("Front shock absorber", "KYB", 2, 11_000m + rng.Next(0, 6) * 1_000));
        }

        // ---- Fuel ----
        var fills = Math.Max(4, span / 22);
        for (var f = 1; f <= fills; f++)
        {
            var off = startOff + (int)(span * (f / (double)(fills + 1)));
            var litres = Math.Round(spec.TankLitres * (0.62m + rng.Next(0, 34) / 100m), 1);
            var perLitre = (spec.Fuel == FuelType.Diesel ? 281m : 268m) + rng.Next(0, 140) / 10m;
            var total = Math.Round(litres * perLitre, 0);
            var station = MockCatalog.FuelStations[(index + f) % MockCatalog.FuelStations.Length];
            var entry = new FuelEntry(car.Id, Day(off), Kilometres.Of(KmAt(off)), litres, Money.Of(total), true, station);
            db.FuelEntries.Add(entry);
            Reading(car, KmAt(off), Day(off), OdometerSource.Fuel);
            if (f % 4 == 0)
            {
                AddDoc(car, DocumentType.Receipt, $"Fuel-receipt-{Day(off):yyyyMMdd}.pdf", FuelReceipt(spec, station, Day(off), litres, perLitre, total, rng), LinkedRecordType.Fuel, entry.Id);
            }
        }

        // ---- Expenses ----
        Expense(car, Day(At(0.15)), ExpenseCategory.Insurance, RoundHundreds(spec.BuyPrice * 0.022m), $"Comprehensive insurance, one year ({MockCatalog.Insurers[index % MockCatalog.Insurers.Length]})");
        Expense(car, Day(At(0.1)), ExpenseCategory.Registration, 6_500 + rng.Next(0, 20) * 1_000, "Annual token tax (Excise and Taxation)");
        Expense(car, Day(At(0.5)), ExpenseCategory.Washing, 1_500, "Wash and interior detailing");
        Expense(car, Day(At(0.8)), ExpenseCategory.Washing, 1_500, "Wash and wax");
        if (spec.Role == CarRole.Rental)
        {
            Expense(car, Day(At(0.65)), ExpenseCategory.Tolls, 1_100 + rng.Next(0, 10) * 100, "Motorway M-2 toll, Lahore to Islamabad");
            Expense(car, Day(At(0.35)), ExpenseCategory.Parking, 600, "Airport parking, customer pick-up");
        }

        db.MaintenanceSchedules.Add(new MaintenanceSchedule(car.Id, ServiceCategory.Oil, "Engine oil and filter", 5_000, 6, isOwnerConfirmed: true));
        db.MaintenanceSchedules.Add(new MaintenanceSchedule(car.Id, ServiceCategory.Brakes, "Brake pads inspection", 10_000, 12, isOwnerConfirmed: true));
        db.MaintenanceSchedules.Add(new MaintenanceSchedule(car.Id, ServiceCategory.Cooling, "Coolant replacement", 40_000, 24, isOwnerConfirmed: false));

        // ---- Rentals and status ----
        switch (spec.Role)
        {
            case CarRole.Rental:
                db.VehicleRentalSettings.Add(new VehicleRentalSettings(car.Id, Money.Of(spec.Rate), Money.Of(spec.Deposit), spec.Rate >= 10_000 ? 2 : 1,
                    "Return the car with the same fuel level. No smoking. Driver's licence and CNIC copy required. Fines and tolls during the rental are the renter's responsibility. Out-of-city trips need the owner's permission."));
                car.ChangeStatus(VehicleStatus.AvailableForRent, _now);
                var (ledgerRows, checkedOut) = Bookings(index, car, spec, everyone, portalIds, KmAt);
                if (checkedOut)
                {
                    car.MarkRentedOut(_now);
                }

                AddDoc(car, DocumentType.Other, $"Rental-ledger-{spec.Plate}.pdf", LedgerStatement(spec, ledgerRows));
                break;
            case CarRole.ForSale:
                car.ChangeStatus(VehicleStatus.ForSale, _now);
                break;
            case CarRole.InPreparation:
                car.ChangeStatus(VehicleStatus.InPreparation, _now);
                break;
            case CarRole.Sold:
                car.RecordSale(Money.Of(spec.SalePrice), Day(-spec.SoldDaysAgo), spec.SoldTo, _now);
                break;
        }
    }

    // ---- Bookings: a believable history per rental car ----

    private (List<string[]> Rows, bool CheckedOut) Bookings(int carIndex, Vehicle car, MockCar spec, IReadOnlyList<Customer> everyone, ISet<Guid> portalIds, Func<int, int> kmAt)
    {
        var rows = new List<string[]>();
        var cursor = -150 + carIndex * 4;
        var n = 0;
        var checkedOut = false;
        var firstFuture = true;
        var minDays = spec.Rate >= 10_000 ? 2 : 1;
        var agreements = new List<(RentalBooking B, Customer C)>();

        while (cursor <= 35)
        {
            var d = Math.Max(minDays, 2 + (n * 3 + carIndex) % 5);
            var startOff = cursor;
            var endOff = cursor + d;
            cursor = endOff + 1 + (n * 5 + carIndex * 2) % 8;
            var customer = everyone[(n + carIndex) % everyone.Count];
            var s = Day(startOff);
            var e = Day(endOff);
            var online = portalIds.Contains(customer.Id);
            var method = online
                ? new[] { PaymentMethod.Card, PaymentMethod.JazzCash, PaymentMethod.Easypaisa }[(n + carIndex) % 3]
                : (n % 2 == 0 ? PaymentMethod.Cash : PaymentMethod.BankTransfer);
            var booking = new RentalBooking(car.Id, customer.Id, s, e, Money.Of(spec.Rate), Money.Of(spec.Deposit));
            var rent = (decimal)spec.Rate * d;
            var nn = n;
            var st = s;
            var m = method;

            string Ref(int salt) => m switch
            {
                PaymentMethod.Card => $"TXN-{st:yyyyMMdd}-{100000 + (nn * 7919 + carIndex * 104729 + salt * 31) % 899999}",
                PaymentMethod.JazzCash => $"JC{4400000 + (nn * 7919 + carIndex * 977 + salt) % 599999}",
                PaymentMethod.Easypaisa => $"EP{7700000 + (nn * 6007 + carIndex * 1031 + salt) % 599999}",
                PaymentMethod.BankTransfer => $"IBFT {40000 + (nn * 313 + carIndex * 71 + salt) % 9999}",
                _ => "Cash",
            };

            if (endOff < 0)
            {
                if (n % 9 == 4)
                {
                    booking.Confirm(Noon(s));
                    booking.AddPayment(s.AddDays(-2), Money.Of(spec.Deposit), method, PaymentKind.Deposit, Ref(1), Noon(s));
                    booking.Cancel(Noon(s));
                    booking.AddPayment(s.AddDays(-1), Money.Of(spec.Deposit), method, PaymentKind.Refund, "Refund " + Ref(2), Noon(s));
                    rows.Add(Row(customer, s, e, "Cancelled", 0, 0));
                }
                else
                {
                    var outKm = kmAt(startOff);
                    var extra = n % 4 == 1 ? 1_500m + n * 700 % 4_000 : 0m;
                    var damage = extra == 0
                        ? "Returned clean, no new damage."
                        : new[] { "Fuel short by a quarter tank.", "Late return by 3 hours.", "Small dent on rear door, repaired.", "Cleaning charge, car returned very dirty." }[n % 4];
                    booking.Confirm(Noon(s));
                    booking.CheckOut(Kilometres.Of(outKm), 100, "Clean, no scratches. Spare tyre and tools present.", Noon(s));
                    booking.Return(Kilometres.Of(outKm + d * (90 + n * 13 % 90)), 100 - 10 - n * 7 % 25, damage, Money.Of(extra), Noon(e));
                    booking.AddPayment(s, Money.Of(spec.Deposit), method, PaymentKind.Deposit, Ref(1), Noon(s));
                    if (n % 3 == 0 && d > 2)
                    {
                        var half = Math.Round(rent / 2m, 0);
                        booking.AddPayment(s, Money.Of(half), method, PaymentKind.Rent, Ref(2), Noon(s));
                        booking.AddPayment(e, Money.Of(rent - half), method, PaymentKind.Rent, Ref(3), Noon(e));
                    }
                    else
                    {
                        booking.AddPayment(s, Money.Of(rent), method, PaymentKind.Rent, Ref(2), Noon(s));
                    }

                    if (extra > 0)
                    {
                        booking.AddPayment(e, Money.Of(extra), online ? method : PaymentMethod.Cash, PaymentKind.Extra, online ? Ref(4) : "Cash", Noon(e));
                    }

                    booking.AddPayment(e, Money.Of(spec.Deposit), online ? method : PaymentMethod.Cash, PaymentKind.Refund, "Deposit returned", Noon(e));
                    booking.Close(Noon(e));
                    rows.Add(Row(customer, s, e, "Closed", rent + extra, rent + extra));
                    agreements.Add((booking, customer));
                }
            }
            else if (startOff <= 0 && endOff > 0)
            {
                booking.Confirm(Noon(s));
                booking.CheckOut(Kilometres.Of(kmAt(startOff)), 100, "Clean, no scratches. Spare tyre and tools present.", Noon(s));
                booking.AddPayment(s, Money.Of(spec.Deposit), method, PaymentKind.Deposit, Ref(1), Noon(s));
                booking.AddPayment(s, Money.Of(rent), method, PaymentKind.Rent, Ref(2), Noon(s));
                rows.Add(Row(customer, s, e, "Checked out", rent, rent));
                checkedOut = true;
            }
            else if (startOff > 0)
            {
                var requested = !firstFuture && n % 2 == 1;
                if (requested && !online)
                {
                    customer = everyone[(n + carIndex + 1) % 5];
                    booking = new RentalBooking(car.Id, customer.Id, s, e, Money.Of(spec.Rate), Money.Of(spec.Deposit));
                }

                var depositPaid = !requested && n % 2 == 0;
                if (!requested)
                {
                    booking.Confirm(_now);
                    if (depositPaid)
                    {
                        booking.AddPayment(_today, Money.Of(spec.Deposit), method, PaymentKind.Deposit, Ref(1), _now);
                    }
                }

                rows.Add(Row(customer, s, e, requested ? "Requested" : "Confirmed", rent, depositPaid ? spec.Deposit : 0));
                firstFuture = false;
            }

            db.RentalBookings.Add(booking);
            n++;
        }

        foreach (var (b, c) in agreements.TakeLast(2))
        {
            AddDoc(car, DocumentType.RentalAgreement, $"Rental-agreement-{b.StartDate:yyyyMMdd}-{c.FullName.Split(' ')[0]}.pdf", Agreement(spec, c, b), LinkedRecordType.Booking, b.Id);
        }

        return (rows, checkedOut);
    }

    private static string[] Row(Customer c, DateOnly s, DateOnly e, string status, decimal total, decimal received) =>
        [c.FullName, $"{s.ToString("d MMM", Inv)} - {e.ToString("d MMM yyyy", Inv)}", status, "Rs " + total.ToString("N0", Inv), "Rs " + received.ToString("N0", Inv)];

    // ---- Small helpers (each record also gets its odometer reading, like the real handlers do) ----

    private DateOnly Day(int offset) => _today.AddDays(offset);

    private static DateTimeOffset Noon(DateOnly day) => new DateTimeOffset(day.ToDateTime(new TimeOnly(12, 0)), Pakistan).ToUniversalTime();

    private static string Workshop(MockCar spec, Random rng) => spec.Workshops[rng.Next(spec.Workshops.Length)];

    private void Reading(Vehicle car, int km, DateOnly day, OdometerSource source)
    {
        var previous = db.OdometerReadings.Local.Where(r => r.VehicleId == car.Id && r.RecordedAt <= Noon(day)).MaxBy(r => r.RecordedAt)?.ReadingKm;
        db.OdometerReadings.Add(OdometerReading.Record(car.Id, Kilometres.Of(km), Noon(day), source, previous));
        car.ApplyOdometer(Kilometres.Of(km), _now);
    }

    private void Service(
        Vehicle car, MockCar spec, DateOnly day, int km, ServiceType type, ServiceCategory category, string title, string workshop, decimal labour,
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
        AddDoc(car, DocumentType.Invoice, $"Invoice-{day:yyyyMMdd}-{title.Split(' ')[0].ToLowerInvariant()}.pdf", Invoice(spec, day, km, title, workshop, labour, items), LinkedRecordType.Service, record.Id);
    }

    private void Expense(Vehicle car, DateOnly day, ExpenseCategory category, decimal amount, string description)
    {
        var expense = new Domain.Records.Expense(car.Id, day, category, Money.Of(amount), description);
        db.Expenses.Add(expense);
        _indexed.Add((car.Id, nameof(Domain.Records.Expense), expense.Id));
    }

    private void AddDoc(Vehicle car, DocumentType type, string fileName, byte[] bytes, LinkedRecordType? linkType = null, Guid? linkId = null)
    {
        if (!_storageOk)
        {
            return;
        }

        var id = Guid.CreateVersion7();
        var key = $"{_ownerId}/{car.Id}/{id:N}.pdf";
        var doc = new Document(_ownerId, car.Id, fileName, "application/pdf", bytes.Length, key, type, _now);
        if (linkType is { } lt && linkId is { } lid)
        {
            doc.LinkTo(lt, lid, _now);
        }

        db.Documents.Add(doc);
        _uploads.Add((key, bytes, "application/pdf"));
    }

    // ---- Storage ----

    private async Task<bool> ProbeStorageAsync(CancellationToken ct)
    {
        try
        {
            await using var probe = new MemoryStream(pdf.Statement(new StatementModel("Storage check", "Piston", [new("Check", Paragraphs: ["ok"])])));
            await storage.UploadAsync($"probe/{Guid.NewGuid():N}.pdf", probe, "application/pdf", ct);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "File storage is not reachable: mock photos and documents are skipped.");
            return false;
        }
    }

    private async Task UploadAllAsync(CancellationToken ct)
    {
        await Parallel.ForEachAsync(_uploads, new ParallelOptions { MaxDegreeOfParallelism = 8, CancellationToken = ct }, async (u, token) =>
        {
            await using var stream = new MemoryStream(u.Bytes);
            await storage.UploadAsync(u.Key, stream, u.ContentType, token);
        });
    }

    private static byte[]? ImageBytes(string name)
    {
        var assembly = typeof(MockDataSeeder).Assembly;
        var resource = assembly.GetManifestResourceNames().FirstOrDefault(r => r.EndsWith("." + name + ".jpg", StringComparison.OrdinalIgnoreCase));
        if (resource is null)
        {
            return null;
        }

        using var stream = assembly.GetManifestResourceStream(resource)!;
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    // ---- Documents (generated PDFs) ----

    private static decimal RoundHundreds(decimal v) => Math.Round(v / 100m, 0) * 100m;

    private static string Rs(decimal value) => "Rs " + value.ToString("N0", Inv);

    private static string Dmy(DateOnly d) => d.ToString("d MMM yyyy", Inv);

    private byte[] Invoice(MockCar spec, DateOnly day, int km, string title, string workshop, decimal labour, (string Part, string? Brand, decimal Quantity, decimal UnitCost)[] items)
    {
        var rows = items.Select(i => new[] { i.Part, i.Brand ?? "-", i.Quantity.ToString("0.##", Inv), Rs(i.UnitCost), Rs(i.Quantity * i.UnitCost) }).ToList();
        rows.Add(["Labour", "-", "1", Rs(labour), Rs(labour)]);
        var total = items.Sum(i => i.Quantity * i.UnitCost) + labour;
        var no = $"INV-{day:yyMMdd}-{1000 + Math.Abs(spec.Plate.Sum(ch => ch)) % 9000}";
        return pdf.Statement(new StatementModel("Workshop invoice", $"{workshop} · {no}",
        [
            new("Vehicle", [("Car", $"{spec.Year} {spec.Make} {spec.Model} {spec.Variant}"), ("Registration", spec.Plate), ("Date", Dmy(day)), ("Odometer", km.ToString("N0", Inv) + " km")]),
            new(title, TableHead: ["Item", "Brand", "Qty", "Unit price", "Amount"], TableRows: rows),
            new("Total", [("Amount due", Rs(total)), ("Payment", "Paid in full"), ("Workshop NTN", "3456789-1")],
                Paragraphs: ["Parts carry the seller's warranty. Labour is guaranteed for 7 days. Thank you for your business."]),
        ]));
    }

    private byte[] FuelReceipt(MockCar spec, string station, DateOnly day, decimal litres, decimal perLitre, decimal total, Random rng) =>
        pdf.Statement(new StatementModel("Fuel receipt", $"{station} · Slip {rng.Next(100000, 999999)}",
        [
            new("Fill-up",
            [
                ("Vehicle", $"{spec.Make} {spec.Model} ({spec.Plate})"), ("Date", Dmy(day)),
                ("Fuel", spec.Fuel == FuelType.Diesel ? "High speed diesel" : "Petrol (Premier)"),
                ("Litres", litres.ToString("0.0", Inv)), ("Rate per litre", "Rs " + perLitre.ToString("N2", Inv)), ("Total", Rs(total)), ("Paid by", "Cash"),
            ]),
        ]));

    private byte[] RegistrationPaper(MockCar spec, string chassis, string engineNo) =>
        pdf.Statement(new StatementModel("Vehicle registration (smart card copy)", "Excise and Taxation Department, Punjab",
        [
            new("Registration", [("Registration No.", spec.Plate), ("Owner", "Muhammad Usman"), ("CNIC", "35202-XXXXXXX-1"), ("City", "Lahore")]),
            new("Vehicle",
            [
                ("Make / Model", $"{spec.Make} {spec.Model}"), ("Variant", spec.Variant), ("Model year", spec.Year.ToString(Inv)), ("Colour", spec.Colour),
                ("Chassis No.", chassis), ("Engine No.", engineNo), ("Engine", spec.Engine), ("Fuel", spec.Fuel.ToString()),
            ]),
        ]));

    private byte[] InsurancePolicy(MockCar spec, string chassis, Random rng, int startOff)
    {
        var insurer = MockCatalog.Insurers[rng.Next(MockCatalog.Insurers.Length)];
        var premium = RoundHundreds(spec.BuyPrice * 0.022m);
        var from = Day(startOff + 20);
        return pdf.Statement(new StatementModel("Comprehensive motor insurance policy", insurer,
        [
            new("Policy",
            [
                ("Policy No.", $"MOT/{from.Year}/{rng.Next(100000, 999999)}"), ("Insured", "Muhammad Usman"),
                ("Period", $"{Dmy(from)} to {Dmy(from.AddYears(1))}"), ("Sum insured", Rs(spec.BuyPrice)), ("Premium", Rs(premium)),
            ]),
            new("Vehicle", [("Car", $"{spec.Year} {spec.Make} {spec.Model}"), ("Registration", spec.Plate), ("Chassis No.", chassis)]),
            new("Cover", Paragraphs:
            [
                "Own damage, theft, fire and third-party liability. Excess: 1% of the sum insured on own-damage claims.",
                "Report any accident within 24 hours and keep the police report (FIR) for theft.",
            ]),
        ]));
    }

    private byte[] Manual(MockCar spec) =>
        pdf.Statement(new StatementModel($"{spec.Year} {spec.Make} {spec.Model} {spec.Variant}: owner's quick reference",
            "Compiled for the Piston workshop. Check the maker's official manual for exact values.",
        [
            new("Specifications",
            [
                ("Engine", spec.Engine), ("Fuel", spec.Fuel.ToString()), ("Transmission", spec.Gear.ToString()), ("Fuel tank", spec.TankLitres + " litres"),
                ("Engine oil", $"{spec.OilGrade}, {spec.OilLitres}"), ("Tyres", $"{spec.Tyres} at {spec.TyrePsi} psi (cold)"),
            ]),
            new("Warning lights", TableHead: ["Light", "Meaning", "What to do"], TableRows:
            [
                ["Oil can (red)", "Low oil pressure", "Stop the engine at once, check the oil level"],
                ["Battery (red)", "Charging fault", "Drive to a workshop, switch off AC and lights"],
                ["Engine (amber)", "Engine management fault", "Get it scanned soon, avoid hard driving"],
                ["Brake (red)", "Handbrake on or low brake fluid", "Check the handbrake, then the fluid level"],
                ["ABS (amber)", "ABS fault", "Brakes still work, have the system checked"],
                ["Temperature (red)", "Engine overheating", "Pull over, let it cool, never open a hot radiator cap"],
            ]),
            new("Changing a flat tyre", Paragraphs:
            [
                "1. Park on level ground, apply the handbrake and switch on the hazard lights.",
                "2. Loosen the wheel nuts a little before lifting the car, then place the jack at the marked jacking point.",
                "3. Lift the car, remove the nuts and the wheel, fit the spare and tighten the nuts in a star pattern.",
                "4. Lower the car, tighten the nuts fully and check the spare's pressure at the next fuel station.",
            ]),
            new("Jump starting", Paragraphs:
            [
                "Connect red to the flat battery's positive, the other red to the good battery's positive, black to the good battery's negative and the last black to bare metal on the engine. Start the helping car first, then yours.",
            ]),
        ]));

    private byte[] ServiceSchedule(MockCar spec) =>
        pdf.Statement(new StatementModel($"{spec.Make} {spec.Model}: service schedule", "Typical intervals for Pakistani driving conditions (dust and heat)",
        [
            new("Schedule", TableHead: ["Interval", "Work to do"], TableRows:
            [
                ["Every 5,000 km or 6 months", $"Engine oil ({spec.OilGrade}, {spec.OilLitres}) and oil filter. Check all fluid levels."],
                ["Every 10,000 km", "Air filter (clean or replace in dusty areas), tyre rotation, wheel alignment, brake inspection."],
                ["Every 20,000 km", "Spark plugs (petrol), cabin (AC) filter, fuel filter inspection."],
                ["Every 40,000 km", "Coolant, brake fluid, gearbox oil, drive belts check."],
                ["Every 80,000 km", "Timing belt or chain inspection, suspension bushes, shock absorbers."],
            ]),
            new("Notes", Paragraphs:
            [
                "Use the oil grade written above. Change the oil sooner if the car is used for short city trips or as a rental.",
                "Keep every invoice: a full service history raises the resale value.",
            ]),
        ]));

    private byte[] LedgerStatement(MockCar spec, List<string[]> rows)
    {
        var received = rows.Sum(r => decimal.Parse(r[4][3..].Replace(",", string.Empty), Inv));
        return pdf.Statement(new StatementModel($"Rental ledger: {spec.Make} {spec.Model} {spec.Variant}", $"{spec.Plate} · up to {Dmy(_today)}",
        [
            new("Bookings", TableHead: ["Renter", "Dates", "Status", "Total", "Received"], TableRows: rows),
            new("Summary", [("Daily rate", Rs(spec.Rate)), ("Security deposit", Rs(spec.Deposit)), ("Bookings", rows.Count.ToString(Inv)), ("Received so far", Rs(received))]),
        ]));
    }

    private byte[] Agreement(MockCar spec, Customer c, RentalBooking b) =>
        pdf.Statement(new StatementModel("Vehicle rental agreement", $"{spec.Make} {spec.Model} {spec.Plate}",
        [
            new("Parties", [("Owner", "Muhammad Usman, Lahore"), ("Renter", c.FullName), ("Renter CNIC", c.Cnic ?? "-"), ("Driving licence", c.LicenceNo ?? "-")]),
            new("Rental",
            [
                ("From", Dmy(b.StartDate)), ("Return by", Dmy(b.EndDate)), ("Days", b.Days.ToString(Inv)), ("Daily rate", Rs(b.DailyRate.Amount)),
                ("Total", Rs(b.TotalAmount.Amount)), ("Security deposit", Rs(b.Deposit.Amount)),
            ]),
            new("Terms", Paragraphs:
            [
                "The renter returns the car on the return date with the same fuel level, pays for fuel, tolls, fines and any damage during the rental, and does not sub-let the car.",
                "The deposit is returned after the car is checked on return.",
            ]),
        ]));
}
