using System.Text;
using System.Text.Json;
using Piston.Application.Ai;
using Piston.Application.Common;
using Piston.Application.Jobs;
using Piston.Application.Passports;
using Piston.Application.Records;
using Piston.Domain.Common;
using Piston.Domain.Documents;
using Piston.Domain.Jobs;
using Piston.Domain.Knowledge;
using Piston.Domain.Maintenance;
using Piston.Domain.Passports;
using Piston.Domain.Records;
using Piston.Domain.ReferenceData;

namespace Piston.Application.Tests.Ai;

public class InsightsAndPlannerTests
{
    private readonly Harness _h = new();

    private GetVehicleInsightsHandler Insights() => new(_h.User(), _h.Vehicles, _h.Records, _h.Explainer, _h.Clock);

    private MaintenancePlanBuilder Plan => new(_h.Maintenance, _h.Records, _h.Clock);

    private static ServiceRecord Oil(Guid car, DateOnly date, int km) =>
        new(car, date, Kilometres.Of(km), ServiceType.Maintenance, ServiceCategory.Oil, "Oil change", Money.Of(1_500));

    [Fact]
    public async Task Insights_are_facts_from_csharp_and_the_ai_is_only_asked_when_requested()
    {
        var civic = _h.AddCivic();
        _h.Records.Services.Add(Oil(civic.Id, new DateOnly(2026, 2, 1), 55_000)); // over 6 months ago
        _h.Ai.Reply = "• Your car is due a service.";

        var plain = (await Insights().HandleAsync(new GetVehicleInsightsQuery(civic.Id))).Value;
        Assert.Empty(_h.Ai.Requests);
        var explained = (await Insights().HandleAsync(new GetVehicleInsightsQuery(civic.Id, Explain: true))).Value;

        Assert.Equal("service_gap", Assert.Single(plain.Facts).Code);
        Assert.Null(plain.Explanation);
        Assert.Equal("• Your car is due a service.", explained.Explanation);
        Assert.Equal(AiPrompts.Insights, _h.Ai.Requests.Single().SystemPrompt);
        Assert.Contains("Service overdue by time", _h.Ai.LastPrompt);
    }

    [Fact]
    public async Task With_the_ai_off_insights_still_show_their_facts()
    {
        var civic = _h.AddCivic();
        _h.Records.Services.Add(Oil(civic.Id, new DateOnly(2026, 2, 1), 55_000));
        _h.Ai.IsEnabled = false;

        var result = (await Insights().HandleAsync(new GetVehicleInsightsQuery(civic.Id, Explain: true))).Value;

        Assert.Single(result.Facts);
        Assert.False(result.AiUsed);
        Assert.Equal(AiExplainer.OffNotice, result.Notice);
    }

    [Fact]
    public async Task Suggested_intervals_are_added_once_and_never_raise_reminders_until_confirmed()
    {
        var civic = _h.AddCivic();
        var reference = new FakeReferenceData([new ServiceIntervalTemplate(ServiceCategory.Oil, "Engine oil and filter", 5_000, 6),
            new ServiceIntervalTemplate(ServiceCategory.Brakes, "Brake fluid", null, 24)]);
        var suggest = new SuggestSchedulesHandler(_h.User(), _h.Vehicles, reference, _h.Maintenance, Plan, _h.Audit, _h.UnitOfWork);

        var plan = (await suggest.HandleAsync(new SuggestSchedulesCommand(civic.Id))).Value;
        await suggest.HandleAsync(new SuggestSchedulesCommand(civic.Id));

        Assert.Equal(2, plan.Items.Count);
        Assert.Equal(2, _h.Maintenance.Items.Count); // the second call added nothing
        Assert.All(plan.Items, i => Assert.False(i.IsConfirmed));
        Assert.All(plan.Items, i => Assert.Null(i.State));
    }

    [Fact]
    public async Task A_confirmed_interval_is_due_from_the_last_matching_service()
    {
        var civic = _h.AddCivic(odometer: 80_000);
        _h.Records.Services.Add(Oil(civic.Id, new DateOnly(2026, 9, 12), 78_200));
        var schedule = new MaintenanceSchedule(civic.Id, ServiceCategory.Oil, "Engine oil and filter", 5_000, 6, isOwnerConfirmed: false);
        _h.Maintenance.Add(schedule);
        var confirm = new ConfirmScheduleHandler(_h.User(), _h.Vehicles, _h.Maintenance, Plan, _h.Audit, _h.UnitOfWork, _h.Clock);

        var item = Assert.Single((await confirm.HandleAsync(new ConfirmScheduleCommand(schedule.Id, 5_000, 6))).Value.Items);

        Assert.True(item.IsConfirmed);
        Assert.Equal(MaintenanceState.Ok, item.State);
        Assert.Equal(83_200, item.DueAtKm);
        Assert.Equal(3_200, item.KmLeft);
        Assert.Equal(new DateOnly(2027, 3, 12), item.DueOn);
    }

    [Fact]
    public async Task The_ai_explains_only_confirmed_intervals_and_cannot_change_them()
    {
        var civic = _h.AddCivic(odometer: 80_000);
        var confirmed = new MaintenanceSchedule(civic.Id, ServiceCategory.Oil, "Engine oil and filter", 5_000, 6, isOwnerConfirmed: true);
        _h.Maintenance.Add(confirmed);
        _h.Maintenance.Add(new MaintenanceSchedule(civic.Id, ServiceCategory.Cooling, "Coolant", 40_000, 24, isOwnerConfirmed: false));
        _h.Ai.Reply = "Change the oil every 3,000 km.";
        var handler = new GetMaintenancePlanHandler(_h.User(), _h.Vehicles, Plan, _h.Explainer);

        var plan = (await handler.HandleAsync(new GetMaintenancePlanQuery(civic.Id, Explain: true))).Value;

        Assert.Contains("every 5,000 km", _h.Ai.LastPrompt);
        Assert.DoesNotContain("Coolant", _h.Ai.LastPrompt);
        Assert.Equal(5_000, plan.Items.Single(i => i.IsConfirmed).IntervalKm); // the AI's words change no number
        Assert.Equal(5_000, confirmed.IntervalKm);
    }

    [Fact]
    public async Task Resale_readiness_lists_what_a_buyer_will_miss()
    {
        var civic = _h.AddCivic();
        var handler = new GetResaleReadinessHandler(_h.User(), _h.Vehicles, _h.Records, _h.Documents, _h.Passports, _h.Costs, _h.Explainer, _h.Clock);

        var result = (await handler.HandleAsync(new GetResaleReadinessQuery(civic.Id))).Value;

        Assert.False(result.Checks.Single(c => c.Code == "photo").Passed);
        Assert.False(result.Checks.Single(c => c.Code == "service_history").Passed);
        Assert.True(result.Checks.Single(c => c.Code == "odometer").Passed);
        Assert.InRange(result.Score, 1, 50);
        Assert.Empty(_h.Ai.Requests); // no listing draft asked for
    }

    private sealed class FakeReferenceData(IReadOnlyList<ServiceIntervalTemplate> templates) : IReferenceDataRepository
    {
        public Task<IReadOnlyList<VehicleMake>> ListMakesAsync(CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<VehicleMake>>([]);

        public Task<IReadOnlyList<ServiceIntervalTemplate>> ListIntervalTemplatesAsync(CancellationToken cancellationToken = default) => Task.FromResult(templates);
    }
}

public class InvoiceReaderTests
{
    private const string ModelJson = """
        {"date":"2026-11-20","workshop":"ABC Motors","odometerKm":"79,500","title":"Oil change","serviceType":"Maintenance","category":"Oil",
         "labourCost":1500,"items":[{"partName":"Engine oil 4L","brand":"Shell","quantity":1,"unitCost":"Rs 7,000"},{"partName":"Oil filter","quantity":1,"unitCost":900}],
         "total":9400,"notes":null}
        """;

    private readonly Harness _h = new();

    private InvoiceExtractionJobHandler Reader => new(_h.Documents, _h.Vehicles, _h.Storage, [new FakeTextExtractor()], _h.Ai, _h.Indexer, _h.Clock);

    private ConfirmInvoiceHandler Confirm(Guid? user = null) => new(
        _h.User(user), _h.Jobs, _h.Documents, new AddServiceRecordValidator(_h.Clock), new AddExpenseValidator(_h.Clock),
        new AddServiceRecordHandler(new AddServiceRecordValidator(_h.Clock), _h.Writer(user), _h.Records),
        new AddExpenseHandler(new AddExpenseValidator(_h.Clock), _h.Writer(user), _h.Records),
        _h.Audit, _h.UnitOfWork, _h.Clock);

    private (ProcessingJob Job, Document Document) Upload(Guid car, string text = "ABC MOTORS INVOICE\nEngine oil 4L Rs 7,000\nOil filter Rs 900\nLabour Rs 1,500\nTotal Rs 9,400")
    {
        var key = $"{_h.Owner}/{car}/inv.pdf";
        _h.Storage.Files[key] = Encoding.UTF8.GetBytes(text);
        var doc = new Document(_h.Owner, car, "invoice.pdf", "application/pdf", 100, key, DocumentType.Invoice, _h.Clock.UtcNow);
        _h.Documents.Items.Add(doc);
        var job = new ProcessingJob(_h.Owner, JobType.InvoiceExtraction, JsonSerializer.Serialize(new InvoiceJobPayload(car, doc.Id), JobScheduler.Json));
        job.Start(_h.Clock.UtcNow);
        _h.Jobs.Items.Add(job);
        return (job, doc);
    }

    private async Task<InvoiceJobResult> RunAsync(ProcessingJob job)
    {
        var json = await Reader.RunAsync(job, default);
        job.Complete(json, _h.Clock.UtcNow);
        return JsonSerializer.Deserialize<InvoiceJobResult>(json, JobScheduler.Json)!;
    }

    private static ConfirmInvoiceCommand Accept(Guid jobId, InvoiceDraft d) => new(
        jobId, d.Date!.Value, d.OdometerKm!.Value, d.Type, d.Category, d.Title, d.Workshop, null, d.LabourCost,
        d.Items.Select(i => new ServiceItemInput(i.PartName, i.Brand, i.Quantity, i.UnitCost)).ToList(), []);

    [Fact]
    public void The_models_json_is_checked_and_cleaned_in_csharp()
    {
        var draft = InvoiceDraftBuilder.FromModelJson("Here you go: " + ModelJson.Replace("2026-11-20", "2027-01-01").Replace("9400", "12000").Replace("\"Oil\",", "\"Wheels\","), 80_000, new DateOnly(2026, 11, 27));

        Assert.Null(draft.Date); // a future date is not trusted
        Assert.Equal(79_500, draft.OdometerKm);
        Assert.Equal(7_000, draft.Items[0].UnitCost); // "Rs 7,000" read as a number
        Assert.Equal(ServiceCategory.Other, draft.Category); // unknown category
        Assert.Equal(9_400, draft.CalculatedTotal);
        Assert.Contains(draft.Warnings, w => w.Contains("future"));
        Assert.Contains(draft.Warnings, w => w.Contains("Rs 9,400") && w.Contains("Rs 12,000"));
    }

    [Fact]
    public void An_answer_that_is_not_json_is_refused() =>
        Assert.Throws<JsonException>(() => InvoiceDraftBuilder.FromModelJson("Sorry, I cannot read this.", 0, new DateOnly(2026, 11, 27)));

    [Fact]
    public async Task Reading_an_invoice_makes_a_draft_and_searchable_text_but_no_record()
    {
        var civic = _h.AddCivic(odometer: 80_000);
        var (job, doc) = Upload(civic.Id);
        _h.Ai.Reply = ModelJson;

        var result = await RunAsync(job);

        Assert.True(result.AiUsed);
        Assert.Equal(("ABC Motors", 9_400m, 2), (result.Draft.Workshop, result.Draft.CalculatedTotal, result.Draft.Items.Count));
        Assert.Empty(result.Draft.Warnings);
        Assert.Empty(_h.Records.Services);                  // nothing saved before the owner confirms
        Assert.True(_h.Ai.Requests.Single().JsonOutput);
        Assert.Contains("Oil filter Rs 900", _h.Ai.LastPrompt);
        var indexed = Assert.Single(_h.Knowledge.Documents);
        Assert.Equal((KnowledgeSourceType.Invoice, (Guid?)doc.Id), (indexed.SourceType, indexed.SourceId));
    }

    [Fact]
    public async Task With_the_ai_off_the_owner_gets_an_empty_draft_and_the_text()
    {
        var civic = _h.AddCivic();
        var (job, _) = Upload(civic.Id);
        _h.Ai.IsEnabled = false;

        var result = await RunAsync(job);

        Assert.False(result.AiUsed);
        Assert.Empty(result.Draft.Items);
        Assert.Contains("Total Rs 9,400", result.TextPreview);
        Assert.Empty(_h.Ai.Requests);
    }

    [Fact]
    public async Task A_failing_model_is_retried_and_the_last_attempt_falls_back_to_an_empty_draft()
    {
        var civic = _h.AddCivic();
        var (job, _) = Upload(civic.Id);
        _h.Ai.Fail = true;

        await Assert.ThrowsAsync<AiUnavailableException>(() => Reader.RunAsync(job, default)); // attempt 1: retry later
        Assert.Empty(_h.Knowledge.Documents);                                                  // a failed attempt adds nothing
        job.Fail("busy", _h.Clock.UtcNow);
        job.Start(_h.Clock.UtcNow);
        job.Fail("busy", _h.Clock.UtcNow);
        job.Start(_h.Clock.UtcNow);                                                            // attempt 3 = the last
        var last = JsonSerializer.Deserialize<InvoiceJobResult>(await Reader.RunAsync(job, default), JobScheduler.Json)!;

        Assert.False(last.AiUsed);
        Assert.Contains("rate limit", last.Notice);
    }

    [Fact]
    public async Task Confirming_creates_the_service_attaches_the_invoice_and_cannot_be_done_twice()
    {
        var civic = _h.AddCivic(odometer: 80_000);
        var (job, doc) = Upload(civic.Id);
        _h.Ai.Reply = ModelJson;
        var draft = (await RunAsync(job)).Draft;

        var saved = await Confirm().HandleAsync(Accept(job.Id, draft));
        var again = await Confirm().HandleAsync(Accept(job.Id, draft));

        var service = Assert.Single(_h.Records.Services);
        Assert.Equal(9_400, service.TotalCost.Amount);
        Assert.Equal((LinkedRecordType.Service, (Guid?)service.Id), (doc.LinkedRecordType, doc.LinkedRecordId));
        Assert.Equal(saved.Value.Service.Id, JsonSerializer.Deserialize<InvoiceJobResult>(job.ResultJson!, JobScheduler.Json)!.ConfirmedServiceId);
        Assert.Equal("already_confirmed", again.Error!.Code);
    }

    [Fact]
    public async Task Another_owner_cannot_confirm_the_draft()
    {
        var civic = _h.AddCivic(odometer: 80_000);
        var (job, _) = Upload(civic.Id);
        _h.Ai.Reply = ModelJson;
        var draft = (await RunAsync(job)).Draft;

        var result = await Confirm(_h.Stranger).HandleAsync(Accept(job.Id, draft));

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Empty(_h.Records.Services);
    }
}

public class BuyerAssistantTests
{
    private readonly Harness _h = new();

    private PublicPassportBuilder Builder => new(_h.Passports, _h.Vehicles, _h.Records, _h.Documents, _h.Costs, _h.Storage, _h.Clock);

    private AskPassportHandler Ask() => new(new AskPassportValidator(), Builder, _h.Retriever, _h.Explainer, _h.Audit, _h.UnitOfWork);

    private string Share(Guid car, params PassportSection[] sections)
    {
        var token = PassportToken.New();
        _h.Passports.Add(new PassportShare(car, PassportToken.Hash(token), sections, [], null));
        return token;
    }

    [Fact]
    public async Task The_buyer_assistant_sees_only_the_shared_passport_and_public_guides()
    {
        var civic = _h.AddCivic();
        civic.RecordPurchase(Money.Of(4_500_000), new DateOnly(2025, 1, 10), "Ali Motors", _h.Clock.UtcNow);
        _h.Records.Services.Add(new ServiceRecord(civic.Id, new DateOnly(2026, 9, 12), Kilometres.Of(78_200), ServiceType.Maintenance, ServiceCategory.Oil,
            "Oil change", Money.Of(1_500), workshop: "ABC Motors"));
        _h.Records.Add(new Expense(civic.Id, new DateOnly(2026, 11, 2), ExpenseCategory.Insurance, Money.Of(30_000), "Policy renewal"));
        _h.Knowledge.Seed("Owner note", KnowledgeScope.Owner, _h.Owner, civic.Id, "PRIVATE odometer note");
        _h.Knowledge.Seed("Inspection checklist", KnowledgeScope.Global, null, null, "Check the odometer readings against the service history.");
        var token = Share(civic.Id, PassportSection.Profile, PassportSection.ServiceHistory);
        _h.Ai.Reply = "The oil was changed on 12 Sep 2026 [P]. Compare odometer readings [G1].";

        var answer = (await Ask().HandleAsync(new AskPassportCommand(token, "Are the odometer readings fine?"))).Value;

        Assert.Contains("ABC Motors", _h.Ai.LastPrompt);        // shared service history
        Assert.DoesNotContain("4,500,000", _h.Ai.LastPrompt);   // purchase price is never shared
        Assert.DoesNotContain("Policy renewal", _h.Ai.LastPrompt); // expenses section not shared
        Assert.DoesNotContain("PRIVATE", _h.Ai.LastPrompt);     // owner's knowledge is not searched
        Assert.Null(_h.Search.Last!.OwnerId);
        Assert.Equal(["P", "G1"], answer.Sources.Select(s => s.Ref));
        Assert.Equal(AiPrompts.Buyer, _h.Ai.Requests.Single().SystemPrompt);
    }

    [Fact]
    public async Task A_revoked_passport_cannot_be_asked_about()
    {
        var civic = _h.AddCivic();
        var token = Share(civic.Id, PassportSection.Profile);
        _h.Passports.Items.Single().Revoke(_h.Clock.UtcNow);

        var result = await Ask().HandleAsync(new AskPassportCommand(token, "Anything?"));

        Assert.Equal(ErrorType.NotFound, result.Error!.Type);
        Assert.Empty(_h.Ai.Requests);
    }
}
