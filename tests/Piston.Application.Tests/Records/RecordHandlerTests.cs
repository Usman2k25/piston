using Piston.Application.Common;
using Piston.Application.Records;
using Piston.Domain.Common;
using Piston.Domain.Documents;
using Piston.Domain.Records;
using Piston.Domain.Vehicles;

namespace Piston.Application.Tests.Records;

public class RecordHandlerTests
{
    private readonly Harness _h = new();

    private AddFuelEntryHandler AddFuel(Guid? user = null) => new(new AddFuelEntryValidator(_h.Clock), _h.Writer(user), _h.Records);

    private AddServiceRecordHandler AddService() => new(new AddServiceRecordValidator(_h.Clock), _h.Writer(), _h.Records);

    private static AddFuelEntryCommand Fill(Guid car, int day, int km, decimal litres = 35, decimal price = 9_800, bool full = true) =>
        new(car, new DateOnly(2026, 11, day), km, litres, price, full, "PSO Gulberg");

    [Fact]
    public async Task Adding_fuel_saves_once_records_a_reading_moves_the_odometer_and_clears_the_cost_cache()
    {
        var civic = _h.AddCivic();

        var result = await AddFuel().HandleAsync(Fill(civic.Id, 20, 60_450));

        Assert.True(result.IsSuccess);
        Assert.Single(_h.Records.Fuel);
        var reading = Assert.Single(_h.Records.Odometer);
        Assert.Equal(OdometerSource.Fuel, reading.Source);
        Assert.False(reading.IsFlagged);
        Assert.Equal(60_450, civic.CurrentOdometerKm.Value);
        Assert.Equal(1, _h.UnitOfWork.Saves);
        Assert.Equal((_h.Owner, civic.Id), Assert.Single(_h.CostCache.Invalidated));
    }

    [Fact]
    public async Task A_reading_below_the_previous_one_is_saved_but_flagged_and_does_not_lower_the_car()
    {
        var civic = _h.AddCivic();
        await AddFuel().HandleAsync(Fill(civic.Id, 10, 60_500));

        await AddFuel().HandleAsync(Fill(civic.Id, 20, 59_000));

        var latest = _h.Records.Odometer.MaxBy(r => r.RecordedAt)!;
        Assert.True(latest.IsFlagged);
        Assert.Equal(60_500, civic.CurrentOdometerKm.Value);
    }

    [Fact]
    public async Task Back_filling_an_older_record_is_not_flagged()
    {
        var civic = _h.AddCivic();
        await AddFuel().HandleAsync(Fill(civic.Id, 20, 60_500));

        // Entered later, but dated earlier and lower: that is normal history, not a rollback.
        await AddFuel().HandleAsync(Fill(civic.Id, 5, 60_100));

        Assert.All(_h.Records.Odometer, r => Assert.False(r.IsFlagged));
    }

    [Fact]
    public async Task Fuel_on_another_owners_car_is_not_found_and_nothing_is_saved()
    {
        var theirs = _h.AddCivic(owner: _h.Stranger);

        var result = await AddFuel().HandleAsync(Fill(theirs.Id, 20, 60_450));

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Empty(_h.Records.Fuel);
        Assert.Equal(0, _h.UnitOfWork.Saves);
    }

    [Fact]
    public async Task Invalid_fuel_input_is_a_validation_error_per_field()
    {
        var civic = _h.AddCivic();

        var result = await AddFuel().HandleAsync(Fill(civic.Id, 20, 60_450, litres: 0, price: 0) with { Date = new DateOnly(2027, 1, 1) });

        Assert.Equal(ErrorType.Validation, result.Error!.Type);
        Assert.Contains("Litres", result.Error.Details!.Keys);
        Assert.Contains("TotalPrice", result.Error.Details.Keys);
        Assert.Contains("Date", result.Error.Details.Keys);
    }

    [Fact]
    public async Task A_sold_car_takes_no_new_records()
    {
        var civic = _h.AddCivic();
        civic.RecordSale(Money.Of(4_000_000), new DateOnly(2026, 11, 1), "Bilal", _h.Clock.UtcNow);

        var ex = await Assert.ThrowsAsync<DomainException>(() => AddFuel().HandleAsync(Fill(civic.Id, 20, 60_450)));

        Assert.Equal("vehicle_sold", ex.Code);
    }

    [Fact]
    public async Task Service_total_is_labour_plus_parts()
    {
        var civic = _h.AddCivic();
        var command = new AddServiceRecordCommand(civic.Id, new DateOnly(2026, 11, 12), 61_000, ServiceType.Maintenance, ServiceCategory.Oil,
            "Oil change", null, "ABC Motors", 1_500,
            [new ServiceItemInput("Engine oil 4L", "Shell", 1, 7_000), new ServiceItemInput("Oil filter", null, 1, 1_200)]);

        var result = await AddService().HandleAsync(command);

        Assert.Equal(9_700m, result.Value.TotalCost);
        Assert.Equal(8_200m, result.Value.PartsCost);
        Assert.Equal(OdometerSource.Service, Assert.Single(_h.Records.Odometer).Source);
    }

    [Fact]
    public async Task Editing_a_service_replaces_its_part_lines()
    {
        var civic = _h.AddCivic();
        var created = await AddService().HandleAsync(new AddServiceRecordCommand(civic.Id, new DateOnly(2026, 11, 12), 61_000,
            ServiceType.Repair, ServiceCategory.Brakes, "Brake pads", null, null, 1_000, [new ServiceItemInput("Pads", null, 1, 4_000)]));

        var update = new UpdateServiceRecordHandler(new UpdateServiceRecordValidator(_h.Clock), _h.Writer(), _h.Records);
        var result = await update.HandleAsync(new UpdateServiceRecordCommand(created.Value.Id, new DateOnly(2026, 11, 12), 61_000,
            ServiceType.Repair, ServiceCategory.Brakes, "Brake pads + discs", null, null, 1_000,
            [new ServiceItemInput("Pads", null, 1, 4_000), new ServiceItemInput("Discs", null, 2, 6_000)]));

        Assert.Equal(2, result.Value.Items.Count);
        Assert.Equal(17_000m, result.Value.TotalCost);
    }

    [Fact]
    public async Task Deleting_a_record_keeps_its_receipt_but_unattaches_it()
    {
        var civic = _h.AddCivic();
        var fuel = await AddFuel().HandleAsync(Fill(civic.Id, 20, 60_450));
        var receipt = new Document(_h.Owner, civic.Id, "receipt.jpg", "image/jpeg", 1000, "k", DocumentType.Receipt, _h.Clock.UtcNow);
        receipt.LinkTo(LinkedRecordType.Fuel, fuel.Value.Id, _h.Clock.UtcNow);
        _h.Documents.Add(receipt);

        var result = await new DeleteRecordHandler(_h.Writer(), _h.Records, _h.Documents)
            .HandleAsync(new DeleteRecordCommand(RecordKind.Fuel, fuel.Value.Id));

        Assert.True(result.IsSuccess);
        Assert.Empty(_h.Records.Fuel);
        Assert.Null(Assert.Single(_h.Documents.Items).LinkedRecordId);
    }

    [Fact]
    public async Task A_stranger_cannot_delete_my_record()
    {
        var civic = _h.AddCivic();
        var fuel = await AddFuel().HandleAsync(Fill(civic.Id, 20, 60_450));

        var result = await new DeleteRecordHandler(_h.Writer(_h.Stranger), _h.Records, _h.Documents)
            .HandleAsync(new DeleteRecordCommand(RecordKind.Fuel, fuel.Value.Id));

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Single(_h.Records.Fuel);
    }

    [Fact]
    public async Task Expenses_are_saved_and_listed_newest_first()
    {
        var civic = _h.AddCivic();
        var add = new AddExpenseHandler(new AddExpenseValidator(_h.Clock), _h.Writer(), _h.Records);
        await add.HandleAsync(new AddExpenseCommand(civic.Id, new DateOnly(2026, 6, 1), ExpenseCategory.Insurance, 45_000, "TPL"));
        await add.HandleAsync(new AddExpenseCommand(civic.Id, new DateOnly(2026, 11, 2), ExpenseCategory.Washing, 800, null));

        var list = await new ListExpensesHandler(_h.User(), _h.Vehicles, _h.Records, _h.Documents).HandleAsync(new ListExpensesQuery(civic.Id));

        Assert.Equal([ExpenseCategory.Washing, ExpenseCategory.Insurance], list.Value.Select(e => e.Category));
    }
}
