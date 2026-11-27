using Piston.Application.Common;
using Piston.Application.Costs;
using Piston.Application.Records;
using Piston.Domain.Records;

namespace Piston.Application.Tests.Costs;

/// <summary>A small but complete Civic history, checked against numbers worked out by hand.</summary>
public class CostSummaryTests
{
    private readonly Harness _h = new();

    [Fact]
    public async Task Civic_history_gives_the_hand_calculated_numbers()
    {
        var civic = _h.AddCivic(odometer: 60_000);
        var fuel = new AddFuelEntryHandler(new AddFuelEntryValidator(_h.Clock), _h.Writer(), _h.Records);
        var service = new AddServiceRecordHandler(new AddServiceRecordValidator(_h.Clock), _h.Writer(), _h.Records);
        var expense = new AddExpenseHandler(new AddExpenseValidator(_h.Clock), _h.Writer(), _h.Records);

        // Oct: full tank at 60,000 (start of measurement); Nov: partial top-up, then full at 60,600.
        await fuel.HandleAsync(new AddFuelEntryCommand(civic.Id, new DateOnly(2026, 10, 1), 60_000, 40, 11_200, true, null));
        await fuel.HandleAsync(new AddFuelEntryCommand(civic.Id, new DateOnly(2026, 11, 3), 60_300, 20, 5_600, false, null));
        await fuel.HandleAsync(new AddFuelEntryCommand(civic.Id, new DateOnly(2026, 11, 9), 60_600, 25, 7_000, true, null));
        await service.HandleAsync(new AddServiceRecordCommand(civic.Id, new DateOnly(2026, 11, 10), 60_620, ServiceType.Maintenance,
            ServiceCategory.Oil, "Oil change", null, null, 1_500, [new ServiceItemInput("Oil", null, 1, 7_000)]));
        await expense.HandleAsync(new AddExpenseCommand(civic.Id, new DateOnly(2026, 11, 11), ExpenseCategory.Washing, 700, null));

        var summary = await new CostSummaryService(_h.Records, _h.Clock).GetAsync(_h.Owner, civic.Id);

        // Measured: 600 km on 20 + 25 = 45 L → 13.33 km/L; fuel cost 12,600 / 600 = Rs 21 per km.
        Assert.Equal(600, summary.FuelEconomy.DistanceKm);
        Assert.Equal(13.33m, summary.FuelEconomy.KmPerLitre);
        Assert.Equal(21m, summary.FuelEconomy.CostPerKm);

        // Total = fuel 23,800 + service 8,500 + washing 700 = 33,000 over 620 km = Rs 53.23 per km.
        Assert.Equal(23_800m, summary.FuelCost);
        Assert.Equal(8_500m, summary.ServiceCost);
        Assert.Equal(33_000m, summary.TotalCost);
        Assert.Equal(620, summary.DistanceKm);
        Assert.Equal(53.23m, summary.CostPerKm);

        Assert.Equal(11_200m, summary.MonthlySpend.Single(m => m is { Month: 10, Category: "Fuel" }).Amount);
        Assert.Equal(12_600m, summary.MonthlySpend.Single(m => m is { Month: 11, Category: "Fuel" }).Amount);
    }

    [Fact]
    public async Task A_car_with_no_records_has_zero_cost_and_no_per_km_figures()
    {
        var civic = _h.AddCivic();

        var summary = await new CostSummaryService(_h.Records, _h.Clock).GetAsync(_h.Owner, civic.Id);

        Assert.Equal(0m, summary.TotalCost);
        Assert.Null(summary.CostPerKm);
        Assert.Null(summary.FuelEconomy.KmPerLitre);
    }

    [Fact]
    public async Task Cost_summary_of_another_owners_car_is_not_found()
    {
        var theirs = _h.AddCivic(owner: _h.Stranger);

        var result = await new GetCostSummaryHandler(_h.User(), _h.Vehicles, new CostSummaryService(_h.Records, _h.Clock))
            .HandleAsync(new GetCostSummaryQuery(theirs.Id));

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
    }
}
