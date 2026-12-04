using Piston.Application.Common;
using Piston.Application.Records;
using Piston.Domain.Records;

namespace Piston.Application.Tests.Records;

public class OdometerEditTests
{
    private readonly Harness _h = new();

    private AddOdometerReadingHandler Add() => new(new AddOdometerReadingValidator(_h.Clock), _h.Writer());

    private UpdateOdometerReadingHandler Update(Guid? user = null) =>
        new(new UpdateOdometerReadingValidator(_h.Clock), _h.Writer(user), _h.Records, _h.Clock);

    private DeleteOdometerReadingHandler Delete(Guid? user = null) => new(_h.Writer(user), _h.Records);

    private static DateOnly Nov(int day) => new(2026, 11, day);

    [Fact]
    public async Task Fixing_a_typo_unflags_the_next_reading_lowers_the_car_and_clears_the_cost_cache()
    {
        var civic = _h.AddCivic(odometer: 60_000);
        await Add().HandleAsync(new AddOdometerReadingCommand(civic.Id, 60_500, Nov(10)));
        var typo = (await Add().HandleAsync(new AddOdometerReadingCommand(civic.Id, 96_000, Nov(15)))).Value;
        await Add().HandleAsync(new AddOdometerReadingCommand(civic.Id, 61_200, Nov(20)));
        Assert.Contains(_h.Records.Odometer, r => r.IsFlagged);
        Assert.Equal(96_000, civic.CurrentOdometerKm.Value);

        var result = await Update().HandleAsync(new UpdateOdometerReadingCommand(typo.Id, 60_900, null));

        Assert.True(result.IsSuccess);
        Assert.All(_h.Records.Odometer, r => Assert.False(r.IsFlagged));
        Assert.Equal(61_200, civic.CurrentOdometerKm.Value);
        Assert.Contains((_h.Owner, civic.Id), _h.CostCache.Invalidated);
        Assert.Contains(_h.Audit.Events, e => e is { EntityType: nameof(OdometerReading), Action: "Updated" });
    }

    [Fact]
    public async Task Deleting_a_reading_reflags_the_rest()
    {
        var civic = _h.AddCivic(odometer: 60_000);
        var wrong = (await Add().HandleAsync(new AddOdometerReadingCommand(civic.Id, 99_999, Nov(10)))).Value;
        await Add().HandleAsync(new AddOdometerReadingCommand(civic.Id, 60_800, Nov(20)));

        var result = await Delete().HandleAsync(new DeleteOdometerReadingCommand(wrong.Id));

        Assert.True(result.IsSuccess);
        var left = Assert.Single(_h.Records.Odometer);
        Assert.False(left.IsFlagged);
        Assert.Equal(60_800, civic.CurrentOdometerKm.Value);
    }

    [Fact]
    public async Task A_reading_made_by_a_fuel_fill_cannot_be_edited_directly()
    {
        var civic = _h.AddCivic();
        await new AddFuelEntryHandler(new AddFuelEntryValidator(_h.Clock), _h.Writer(), _h.Records)
            .HandleAsync(new AddFuelEntryCommand(civic.Id, Nov(20), 60_450, 35, 9_800, true, null));
        var reading = Assert.Single(_h.Records.Odometer);

        var edit = await Update().HandleAsync(new UpdateOdometerReadingCommand(reading.Id, 60_400, null));
        var delete = await Delete().HandleAsync(new DeleteOdometerReadingCommand(reading.Id));

        Assert.Equal(ErrorType.Conflict, edit.Error!.Type);
        Assert.Equal(ErrorType.Conflict, delete.Error!.Type);
    }

    [Fact]
    public async Task Another_owners_reading_is_not_found()
    {
        var civic = _h.AddCivic();
        var reading = (await Add().HandleAsync(new AddOdometerReadingCommand(civic.Id, 60_500, Nov(10)))).Value;

        var edit = await Update(_h.Stranger).HandleAsync(new UpdateOdometerReadingCommand(reading.Id, 1, null));
        var delete = await Delete(_h.Stranger).HandleAsync(new DeleteOdometerReadingCommand(reading.Id));

        Assert.Equal(ErrorType.NotFound, edit.Error!.Type);
        Assert.Equal(ErrorType.NotFound, delete.Error!.Type);
        Assert.Single(_h.Records.Odometer);
    }

    [Fact]
    public async Task Editing_a_fuel_fill_moves_its_reading_instead_of_leaving_the_old_one()
    {
        var civic = _h.AddCivic(odometer: 60_000);
        var fill = (await new AddFuelEntryHandler(new AddFuelEntryValidator(_h.Clock), _h.Writer(), _h.Records)
            .HandleAsync(new AddFuelEntryCommand(civic.Id, Nov(20), 69_000, 35, 9_800, true, null))).Value;
        Assert.Equal(69_000, civic.CurrentOdometerKm.Value); // typo: should be 60,900

        await new UpdateFuelEntryHandler(new UpdateFuelEntryValidator(_h.Clock), _h.Writer(), _h.Records)
            .HandleAsync(new UpdateFuelEntryCommand(fill.Id, Nov(21), 60_900, 35, 9_800, true, null));

        var reading = Assert.Single(_h.Records.Odometer);
        Assert.Equal(60_900, reading.ReadingKm.Value);
        Assert.Equal(Nov(21), RecordTime.ToPakistanDate(reading.RecordedAt));
        Assert.Equal(60_900, civic.CurrentOdometerKm.Value);
    }
}
