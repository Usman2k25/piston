using Piston.Application.Timeline;
using Piston.Domain.Common;
using Piston.Domain.Records;

namespace Piston.Application.Tests.Timeline;

public class TimelineBuilderTests
{
    private readonly Harness _h = new();

    [Fact]
    public void Entries_are_newest_first_and_receipts_make_them_document_supported()
    {
        var civic = _h.AddCivic();
        civic.RecordPurchase(Money.Of(4_200_000), new DateOnly(2026, 1, 10), "Ali Motors", _h.Clock.UtcNow);
        var fuel = new FuelEntry(civic.Id, new DateOnly(2026, 11, 1), Kilometres.Of(60_500), 35, Money.Of(9_800), true);
        var expense = new Expense(civic.Id, new DateOnly(2026, 6, 1), ExpenseCategory.Insurance, Money.Of(45_000));
        var docs = new Dictionary<Guid, int> { [fuel.Id] = 1 };

        var timeline = TimelineBuilder.Build(civic, [], [fuel], [], [expense], docs);

        Assert.Equal([TimelineEntryKind.Fuel, TimelineEntryKind.Expense, TimelineEntryKind.Purchase], timeline.Select(e => e.Kind));
        Assert.Equal(EvidenceLevel.DocumentSupported, timeline[0].Evidence);
        Assert.Equal(EvidenceLevel.OwnerEntered, timeline[1].Evidence);
        Assert.Equal(4_200_000m, timeline[2].Amount);
    }

    [Fact]
    public void Readings_made_by_fuel_or_service_are_not_repeated_but_flagged_manual_ones_show()
    {
        var civic = _h.AddCivic();
        var at = new DateTimeOffset(2026, 11, 5, 7, 0, 0, TimeSpan.Zero);
        var fromFuel = OdometerReading.Record(civic.Id, Kilometres.Of(60_500), at, OdometerSource.Fuel, null);
        var manual = OdometerReading.Record(civic.Id, Kilometres.Of(59_000), at.AddDays(1), OdometerSource.Manual, Kilometres.Of(60_500));

        var timeline = TimelineBuilder.Build(civic, [fromFuel, manual], [], [], [], new Dictionary<Guid, int>());

        var entry = Assert.Single(timeline);
        Assert.Equal(TimelineEntryKind.Odometer, entry.Kind);
        Assert.True(entry.IsFlagged);
        Assert.Equal(59_000, entry.OdometerKm);
    }
}
