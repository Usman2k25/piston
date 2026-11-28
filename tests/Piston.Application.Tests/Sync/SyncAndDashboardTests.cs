using Piston.Application.Common;
using Piston.Application.Dashboard;
using Piston.Application.Records;
using Piston.Application.Sync;
using Piston.Domain.Common;
using Piston.Domain.Records;

namespace Piston.Application.Tests.Sync;

public class SyncAndDashboardTests
{
    private readonly Harness _h = new();
    private readonly FakeProcessedOperationRepository _processed = new();

    /// <summary>
    /// The push handler and the real add handlers share one unit of work that also commits the markers,
    /// like a single DbContext would.
    /// </summary>
    private PushSyncHandler Push(Guid? user = null)
    {
        var uow = new CommittingUnitOfWork(_processed);
        var writer = new VehicleRecordWriter(_h.User(user), _h.Vehicles, _h.Records, _h.Audit, uow, _h.CostCache, _h.Scheduler, _h.Notifications, _h.Clock);
        return new PushSyncHandler(
            _h.User(user),
            _processed,
            new AddOdometerReadingHandler(new AddOdometerReadingValidator(_h.Clock), writer),
            new AddFuelEntryHandler(new AddFuelEntryValidator(_h.Clock), writer, _h.Records),
            new AddServiceRecordHandler(new AddServiceRecordValidator(_h.Clock), writer, _h.Records),
            new AddExpenseHandler(new AddExpenseValidator(_h.Clock), writer, _h.Records),
            uow,
            _h.Notifications,
            _h.Clock);
    }

    private static SyncOperation Fuel(Guid id, Guid car, decimal litres = 30) =>
        new(id, SyncOperationKind.AddFuel, Fuel: new AddFuelEntryCommand(car, new DateOnly(2026, 11, 20), 60_400, litres, 8_400, true, null));

    [Fact]
    public async Task The_same_offline_operation_pushed_twice_creates_one_record()
    {
        var civic = _h.AddCivic();
        var op = Fuel(Guid.NewGuid(), civic.Id);

        var first = (await Push().HandleAsync(new PushSyncCommand([op]))).Value.Results.Single();
        var again = (await Push().HandleAsync(new PushSyncCommand([op]))).Value.Results.Single(); // the phone never got the first answer

        Assert.Equal(SyncOutcome.Applied, first.Outcome);
        Assert.Equal(SyncOutcome.Duplicate, again.Outcome);
        Assert.Equal(first.ResultId, again.ResultId);
        Assert.Single(_h.Records.Fuel);
        Assert.Equal(first.ResultId, _h.Records.Fuel.Single().Id);
        Assert.Equal([1], _h.Notifications.Synced); // only the push that applied something says so
    }

    [Fact]
    public async Task Invalid_operations_are_rejected_and_leave_no_marker_so_a_corrected_retry_is_possible()
    {
        var civic = _h.AddCivic();
        var id = Guid.NewGuid();

        var result = (await Push().HandleAsync(new PushSyncCommand([Fuel(id, civic.Id, litres: 0)]))).Value.Results.Single();

        Assert.Equal(SyncOutcome.Rejected, result.Outcome);
        Assert.NotNull(result.Message);
        Assert.Empty(_processed.Saved);
        Assert.Empty(_h.Records.Fuel);
    }

    [Fact]
    public async Task An_operation_for_a_car_sold_meanwhile_is_a_conflict()
    {
        var civic = _h.AddCivic();
        civic.RecordSale(Money.Of(3_000_000), _h.Clock.Today, "Bilal", _h.Clock.UtcNow);

        var result = (await Push().HandleAsync(new PushSyncCommand([Fuel(Guid.NewGuid(), civic.Id)]))).Value.Results.Single();

        Assert.Equal(SyncOutcome.Conflict, result.Outcome);
        Assert.Empty(_processed.Saved);
    }

    [Fact]
    public async Task Another_owner_reusing_an_operation_id_learns_nothing()
    {
        var civic = _h.AddCivic();
        var stranger = _h.AddCivic(_h.Stranger);
        var id = Guid.NewGuid();
        await Push().HandleAsync(new PushSyncCommand([Fuel(id, civic.Id)]));

        var result = (await Push(_h.Stranger).HandleAsync(new PushSyncCommand([Fuel(id, stranger.Id)]))).Value.Results.Single();

        Assert.Equal(SyncOutcome.Rejected, result.Outcome);
        Assert.Null(result.ResultId);
        Assert.Single(_h.Records.Fuel);
    }

    [Fact]
    public async Task A_batch_is_applied_in_order_and_each_operation_gets_its_own_outcome()
    {
        var civic = _h.AddCivic();
        var ops = new[]
        {
            Fuel(Guid.NewGuid(), civic.Id),
            new SyncOperation(Guid.NewGuid(), SyncOperationKind.AddExpense, Expense: new AddExpenseCommand(civic.Id, new DateOnly(2026, 11, 21), ExpenseCategory.Washing, 700, null)),
            new SyncOperation(Guid.NewGuid(), SyncOperationKind.AddOdometer), // missing data
        };

        var results = (await Push().HandleAsync(new PushSyncCommand(ops))).Value.Results;

        Assert.Equal([SyncOutcome.Applied, SyncOutcome.Applied, SyncOutcome.Rejected], results.Select(r => r.Outcome));
        Assert.Equal(2, _processed.Saved.Count);
    }

    // ---- Records table ----

    private static DashboardRecordDto Row(RecordKind kind, int day, decimal amount, string category, bool doc = false, string car = "2018 Honda Civic") =>
        new(Guid.NewGuid(), kind, Guid.NewGuid(), car, new DateOnly(2026, 11, day), category, category, amount, null,
            doc ? EvidenceLevel.DocumentSupported : EvidenceLevel.OwnerEntered, doc ? 1 : 0);

    private static readonly DashboardRecordDto[] Rows =
    [
        Row(RecordKind.Fuel, 1, 11_200, "Fuel"),
        Row(RecordKind.Service, 5, 8_500, "Oil", doc: true),
        Row(RecordKind.Expense, 9, 700, "Washing"),
        Row(RecordKind.Fuel, 12, 5_600, "Fuel", car: "2019 Suzuki Cultus"),
        Row(RecordKind.Expense, 20, 25_000, "Insurance", doc: true),
    ];

    [Fact]
    public void The_records_table_filters_by_dates_kind_category_and_evidence_and_totals_all_matches()
    {
        var fuel = RecordTable.Apply(Rows, new GetDashboardRecordsQuery(Kind: RecordKind.Fuel));
        var november = RecordTable.Apply(Rows, new GetDashboardRecordsQuery(From: new DateOnly(2026, 11, 5), To: new DateOnly(2026, 11, 12)));
        var proven = RecordTable.Apply(Rows, new GetDashboardRecordsQuery(Evidence: EvidenceLevel.DocumentSupported));
        var insurance = RecordTable.Apply(Rows, new GetDashboardRecordsQuery(Category: "insurance"));
        var cultus = RecordTable.Apply(Rows, new GetDashboardRecordsQuery(Search: "cultus"));

        Assert.Equal(2, fuel.TotalCount);
        Assert.Equal(16_800, fuel.TotalAmount);
        Assert.Equal(3, november.TotalCount); // 5th, 9th and 12th: both ends included
        Assert.Equal(33_500, proven.TotalAmount);
        Assert.Equal(25_000, Assert.Single(insurance.Items).Amount);
        Assert.Equal(5_600, Assert.Single(cultus.Items).Amount);
    }

    [Fact]
    public void The_records_table_sorts_and_pages_but_totals_cover_every_page()
    {
        var page2 = RecordTable.Apply(Rows, new GetDashboardRecordsQuery(SortBy: RecordSort.Amount, Descending: true, Page: 2, PageSize: 2));

        Assert.Equal([8_500m, 5_600m], page2.Items.Select(r => r.Amount));
        Assert.Equal(5, page2.TotalCount);
        Assert.Equal(51_000, page2.TotalAmount);
        Assert.Equal(new DateOnly(2026, 11, 20), RecordTable.Apply(Rows, new GetDashboardRecordsQuery()).Items[0].Date); // newest first by default
    }
}
