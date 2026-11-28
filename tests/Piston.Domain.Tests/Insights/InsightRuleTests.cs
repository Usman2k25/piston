using Piston.Domain.Common;
using Piston.Domain.Insights;
using Piston.Domain.Jobs;
using Piston.Domain.Records;

namespace Piston.Domain.Tests.Insights;

public class InsightRuleTests
{
    private static readonly Guid Car = Guid.NewGuid();
    private static readonly DateOnly Today = new(2026, 11, 27);

    private static InsightInput Input(
        IEnumerable<FuelEntry>? fuel = null, IEnumerable<ServiceRecord>? services = null, IEnumerable<Expense>? expenses = null, IEnumerable<OdometerReading>? readings = null) =>
        new((fuel ?? []).ToList(), (services ?? []).ToList(), (expenses ?? []).ToList(), (readings ?? []).ToList(), Today);

    private static ServiceRecord Service(DateOnly date, ServiceType type, ServiceCategory category, string title = "Work", decimal labour = 2_000) =>
        new(Car, date, Kilometres.Of(50_000), type, category, title, Money.Of(labour));

    private static FuelEntry Fill(DateOnly date, int km, decimal litres, bool full = true) => new(Car, date, Kilometres.Of(km), litres, Money.Of(litres * 280), full);

    [Fact]
    public void A_reading_lower_than_the_one_before_is_an_alert()
    {
        var first = OdometerReading.Record(Car, Kilometres.Of(60_000), new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), OdometerSource.Manual, null);
        var lower = OdometerReading.Record(Car, Kilometres.Of(55_000), new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), OdometerSource.Manual, first.ReadingKm);

        var insight = Assert.Single(new OdometerRollbackRule().Evaluate(Input(readings: [first, lower])));

        Assert.Equal(InsightSeverity.Alert, insight.Severity);
        Assert.Contains("1 reading(s)", insight.Detail);
    }

    [Fact]
    public void Two_repairs_of_the_same_kind_within_a_year_are_flagged_with_their_total()
    {
        var services = new[]
        {
            Service(new DateOnly(2026, 3, 1), ServiceType.Repair, ServiceCategory.Brakes, "Brake pads", 3_000),
            Service(new DateOnly(2026, 9, 1), ServiceType.Repair, ServiceCategory.Brakes, "Brake caliper", 5_000),
            Service(new DateOnly(2025, 1, 1), ServiceType.Repair, ServiceCategory.Electrical), // only one, and too old
            Service(new DateOnly(2026, 6, 1), ServiceType.Maintenance, ServiceCategory.Brakes), // maintenance is not a repair
        };

        var insight = Assert.Single(new RepeatedRepairRule().Evaluate(Input(services: services)));

        Assert.Equal("repeated_repair_brakes", insight.Code);
        Assert.Contains("Rs 8,000", insight.Detail);
    }

    [Theory]
    [InlineData(2026, 3, 1, true)]  // almost 9 months ago
    [InlineData(2026, 8, 1, false)] // under 4 months ago
    public void Maintenance_older_than_six_months_is_a_service_gap(int y, int m, int d, bool expected)
    {
        var insights = new ServiceGapRule().Evaluate(Input(services: [Service(new DateOnly(y, m, d), ServiceType.Maintenance, ServiceCategory.Oil, "Oil change")]));

        Assert.Equal(expected, insights.Any(i => i.Code == "service_gap"));
    }

    [Fact]
    public void A_latest_tank_more_than_15_percent_worse_than_before_is_a_fuel_economy_drop()
    {
        var fuel = new[]
        {
            Fill(new DateOnly(2026, 8, 1), 10_000, 30),
            Fill(new DateOnly(2026, 8, 15), 10_450, 30), // 15 km/L
            Fill(new DateOnly(2026, 9, 1), 10_900, 30),  // 15 km/L
            Fill(new DateOnly(2026, 9, 15), 11_260, 30), // 12 km/L: 20% lower
        };

        var insight = Assert.Single(new FuelEconomyDropRule().Evaluate(Input(fuel: fuel)));

        Assert.Contains("12 km/L", insight.Detail);
        Assert.Contains("15 km/L", insight.Detail);
    }

    [Fact]
    public void A_small_dip_in_fuel_economy_is_not_reported()
    {
        var fuel = new[]
        {
            Fill(new DateOnly(2026, 8, 1), 10_000, 30),
            Fill(new DateOnly(2026, 8, 15), 10_450, 30),
            Fill(new DateOnly(2026, 9, 1), 10_870, 30), // 14 km/L: under 15% lower
        };

        Assert.Empty(new FuelEconomyDropRule().Evaluate(Input(fuel: fuel)));
    }

    [Fact]
    public void A_month_costing_much_more_than_the_month_before_is_reported()
    {
        var expenses = new[]
        {
            new Expense(Car, new DateOnly(2026, 9, 10), ExpenseCategory.Washing, Money.Of(4_000)),
            new Expense(Car, new DateOnly(2026, 10, 10), ExpenseCategory.Insurance, Money.Of(30_000)),
        };

        var insight = Assert.Single(new CostIncreaseRule().Evaluate(Input(expenses: expenses)));

        Assert.Contains("Rs 30,000", insight.Detail);
        Assert.Contains("Insurance", insight.Detail);
    }

    [Fact]
    public void The_engine_runs_every_rule_and_puts_alerts_first()
    {
        var first = OdometerReading.Record(Car, Kilometres.Of(60_000), new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero), OdometerSource.Manual, null);
        var lower = OdometerReading.Record(Car, Kilometres.Of(50_000), new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero), OdometerSource.Manual, first.ReadingKm);
        var oldService = Service(new DateOnly(2025, 12, 1), ServiceType.Maintenance, ServiceCategory.Oil);

        var insights = InsightEngine.Default.Evaluate(Input(services: [oldService], readings: [first, lower]));

        Assert.Equal(["odometer_rollback", "service_gap"], insights.Select(i => i.Code));
    }

    [Fact]
    public void A_clean_history_has_no_insights() =>
        Assert.Empty(InsightEngine.Default.Evaluate(Input(services: [Service(new DateOnly(2026, 10, 1), ServiceType.Maintenance, ServiceCategory.Oil)])));

    [Fact]
    public void Only_a_completed_job_can_have_its_result_replaced()
    {
        var job = new ProcessingJob(Guid.NewGuid(), JobType.InvoiceExtraction, "{}");
        var now = new DateTimeOffset(2026, 11, 27, 10, 0, 0, TimeSpan.Zero);
        Assert.Throws<DomainException>(() => job.UpdateResult("{}", now));

        job.Start(now);
        job.Complete("{\"draft\":1}", now);
        job.UpdateResult("{\"confirmed\":true}", now);

        Assert.Equal("{\"confirmed\":true}", job.ResultJson);
    }
}
