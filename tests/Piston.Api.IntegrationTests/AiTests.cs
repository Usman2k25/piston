using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Piston.Api.IntegrationTests.Infrastructure;
using Piston.Contracts.Ai;
using Piston.Contracts.Auth;
using Piston.Contracts.Documents;
using Piston.Contracts.Jobs;
using Piston.Contracts.Passports;
using Piston.Contracts.Records;
using Piston.Contracts.Vehicles;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace Piston.Api.IntegrationTests;

/// <summary>
/// Phase 6 end to end on real Postgres (pgvector or full-text search, whichever is available), with a
/// scripted model instead of Groq: RAG with sources and owner isolation, the invoice reader from upload to
/// confirmed record, the buyer assistant, the planner, admin knowledge and the AI rate limit.
/// </summary>
[Collection(DatabaseCollection.Name)]
public class AiTests(DatabaseApiFactory factory)
{
    private static readonly CreateVehicleRequest Civic =
        new("Honda", "Civic", 2018, "Oriel", "LEB-18-7788", FuelType.Petrol, Transmission.Automatic, "Grey", 60_000);

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(TestJson.Options))!;

    private static async Task<VehicleResponse> CreateCivicAsync(HttpClient client) =>
        await ReadAsync<VehicleResponse>(await client.PostAsJsonAsync("/api/vehicles", Civic, TestJson.Options));

    private static async Task WaitAsync(Func<Task<bool>> done)
    {
        var deadline = DateTime.UtcNow.AddSeconds(40);
        while (!await done() && DateTime.UtcNow < deadline)
        {
            await Task.Delay(250);
        }
    }

    /// <summary>Waits until every job of the owner has finished (e.g. the record's IndexRecord job).</summary>
    private static Task WaitForJobsAsync(HttpClient client) => WaitAsync(async () =>
        (await client.GetFromJsonAsync<List<JobResponse>>("/api/jobs", TestJson.Options))!.All(j => j.Status is JobStatus.Completed or JobStatus.Failed));

    private static async Task AddOilChangeAsync(HttpClient client, Guid car)
    {
        var service = new ServiceRecordRequest(Today, 60_200, ServiceType.Maintenance, ServiceCategory.Oil, "Oil change",
            "Engine oil and filter replaced", "ABC Motors", 1_500, [new ServiceItemRequest("Engine oil 4L", "Shell", 1, 7_000)]);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync($"/api/vehicles/{car}/services", service, TestJson.Options)).StatusCode);
        await WaitForJobsAsync(client);
    }

    [DatabaseFact]
    public async Task The_chat_cites_the_owners_indexed_record_and_never_another_owners()
    {
        var (owner, _) = await factory.CreateOwnerClientAsync("rag");
        var (stranger, _) = await factory.CreateOwnerClientAsync("rag-other");
        var car = await CreateCivicAsync(owner);
        await CreateCivicAsync(stranger);
        await AddOilChangeAsync(owner, car.Id);

        var response = await owner.PostAsJsonAsync("/api/ai/chat", new AskAiRequest("When was the oil change at ABC Motors?", VehicleId: car.Id), TestJson.Options);
        var theirs = await ReadAsync<AiAnswerResponse>(
            await stranger.PostAsJsonAsync("/api/ai/chat", new AskAiRequest("When was the oil change at ABC Motors?"), TestJson.Options));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var answer = await ReadAsync<AiAnswerResponse>(response);
        Assert.True(answer.AiUsed);
        var source = Assert.Single(answer.Sources, s => s.SourceType == KnowledgeSourceType.Record); // the scripted model cites every source
        Assert.Equal(KnowledgeSourceType.Record, source.SourceType);
        Assert.Equal(car.Id, source.VehicleId);
        Assert.Contains("ABC Motors", source.Snippet);
        Assert.DoesNotContain(theirs.Sources, s => s.Snippet.Contains("ABC Motors")); // the other owner's search never sees it

        var conversations = (await owner.GetFromJsonAsync<List<AiConversationSummaryResponse>>("/api/ai/conversations", TestJson.Options))!;
        Assert.Contains(conversations, c => c.Id == answer.ConversationId);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/ai/conversations/{answer.ConversationId}")).StatusCode);
    }

    [DatabaseFact]
    public async Task An_invoice_becomes_a_draft_and_only_a_confirmed_draft_becomes_a_record()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("invoice");
        var car = await CreateCivicAsync(client);
        QuestPDF.Settings.License = LicenseType.Community;
        var pdf = Document.Create(d => d.Page(p => p.Content().Text("TEST MOTORS INVOICE\nEngine oil 4L Rs 6,000\nLabour Rs 1,000\nTotal Rs 7,000"))).GeneratePdf();
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(pdf);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "invoice.pdf");
        form.Add(new StringContent(car.Id.ToString()), "vehicleId");

        var upload = await client.PostAsync("/api/ai/invoices", form);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var queued = await ReadAsync<QueuedInvoiceResponse>(upload);
        InvoiceStatusResponse status = null!;
        await WaitAsync(async () => (status = (await client.GetFromJsonAsync<InvoiceStatusResponse>($"/api/ai/invoices/{queued.Job.Id}", TestJson.Options))!).Result is not null
                                    || status.Job.Status == JobStatus.Failed);

        var draft = status.Result!.Draft;
        Assert.Equal("Test Motors", draft.Workshop);
        Assert.Contains("TEST MOTORS INVOICE", status.Result.TextPreview); // PdfPig read the PDF
        Assert.Empty((await client.GetFromJsonAsync<List<ServiceRecordResponse>>($"/api/vehicles/{car.Id}/services", TestJson.Options))!);

        var confirm = new ConfirmInvoiceRequest(Today, draft.OdometerKm!.Value, draft.Type, draft.Category, draft.Title, draft.Workshop, null, draft.LabourCost,
            draft.Items.Select(i => new ServiceItemRequest(i.PartName, i.Brand, i.Quantity, i.UnitCost)).ToList());
        var saved = await client.PostAsJsonAsync($"/api/ai/invoices/{queued.Job.Id}/confirm", confirm, TestJson.Options);
        var again = await client.PostAsJsonAsync($"/api/ai/invoices/{queued.Job.Id}/confirm", confirm, TestJson.Options);

        Assert.Equal(HttpStatusCode.Created, saved.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        var service = Assert.Single((await client.GetFromJsonAsync<List<ServiceRecordResponse>>($"/api/vehicles/{car.Id}/services", TestJson.Options))!);
        Assert.Equal(7_000, service.TotalCost);
        var document = Assert.Single((await client.GetFromJsonAsync<List<DocumentResponse>>($"/api/vehicles/{car.Id}/documents", TestJson.Options))!);
        Assert.Equal((LinkedRecordType.Service, (Guid?)service.Id), (document.LinkedRecordType, document.LinkedRecordId));
    }

    [DatabaseFact]
    public async Task A_buyer_can_ask_about_a_shared_passport_until_it_is_revoked()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("buyer-ai");
        var car = await CreateCivicAsync(client);
        await AddOilChangeAsync(client, car.Id);
        var created = await ReadAsync<CreatedPassportResponse>(await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/passports",
            new CreatePassportRequest([PassportSection.Profile, PassportSection.ServiceHistory]), TestJson.Options));
        var anonymous = factory.CreateClient();

        var asked = await anonymous.PostAsJsonAsync($"/api/public/passports/{created.Token}/ask", new AskPassportRequest("Was the oil changed?"), TestJson.Options);
        await client.DeleteAsync($"/api/passports/{created.Share.Id}");
        var afterRevoke = await anonymous.PostAsJsonAsync($"/api/public/passports/{created.Token}/ask", new AskPassportRequest("Was the oil changed?"), TestJson.Options);

        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        Assert.Equal("P", (await ReadAsync<PassportAnswerResponse>(asked)).Sources[0].Ref);
        Assert.Contains(factory.Ai.Requests, r => r.Messages[^1].Content.Contains("ABC Motors") && r.Messages[^1].Content.Contains("PASSPORT DATA"));
        Assert.Equal(HttpStatusCode.NotFound, afterRevoke.StatusCode);
    }

    [DatabaseFact]
    public async Task Suggested_intervals_become_reminders_only_when_confirmed()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("planner");
        var car = await CreateCivicAsync(client);
        await AddOilChangeAsync(client, car.Id);

        var suggested = await ReadAsync<MaintenancePlanResponse>(await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/maintenance-schedules/suggest", new { }, TestJson.Options));
        Assert.NotEmpty(suggested.Items);
        Assert.All(suggested.Items, i => Assert.Null(i.State));

        var oil = suggested.Items.First(i => i.Category == ServiceCategory.Oil);
        var confirmed = await ReadAsync<MaintenancePlanResponse>(await client.PutAsJsonAsync($"/api/maintenance-schedules/{oil.ScheduleId}/confirm",
            new ConfirmScheduleRequest(oil.IntervalKm, oil.IntervalMonths), TestJson.Options));
        var item = confirmed.Items.Single(i => i.ScheduleId == oil.ScheduleId);

        Assert.True(item.IsConfirmed);
        Assert.NotNull(item.State);
        Assert.Equal(60_200 + oil.IntervalKm, item.DueAtKm);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/vehicles/{car.Id}/insights")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/vehicles/{car.Id}/resale-readiness")).StatusCode);
    }

    [DatabaseFact]
    public async Task An_admin_guide_is_indexed_and_quoted_to_owners()
    {
        var admin = factory.CreateClient();
        var login = await ReadAsync<AuthResponse>(await admin.PostAsJsonAsync("/api/auth/login",
            new LoginRequest(DatabaseApiFactory.AdminEmail, DatabaseApiFactory.AdminPassword), TestJson.Options));
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        var marker = "Zorbulator" + Guid.NewGuid().ToString("N")[..6]; // a made-up word only this guide contains
        using var form = new MultipartFormDataContent
        {
            { new StringContent($"# Cooling\n\nThe radiator cools the engine coolant. The {marker} valve is a test word."), "file", "cooling.md" },
            { new StringContent("Test cooling guide"), "title" },
        };

        var upload = await admin.PostAsync("/api/admin/knowledge", form);
        Assert.Equal(HttpStatusCode.Accepted, upload.StatusCode);
        var guide = (await ReadAsync<QueuedKnowledgeResponse>(upload)).Document;
        try
        {
            await WaitAsync(async () => (await admin.GetFromJsonAsync<List<KnowledgeDocumentResponse>>("/api/admin/knowledge", TestJson.Options))!
                .Any(d => d.Id == guide.Id && d.Chunks > 0));
            var (owner, _) = await factory.CreateOwnerClientAsync("guide-reader");

            var answer = await ReadAsync<AiAnswerResponse>(await owner.PostAsJsonAsync("/api/ai/chat",
                new AskAiRequest($"What does the {marker} valve on the radiator do?"), TestJson.Options));

            Assert.Contains(answer.Sources, s => s.Scope == KnowledgeScope.Global && s.Snippet.Contains(marker));
            Assert.Equal(HttpStatusCode.Forbidden, (await owner.GetAsync("/api/admin/knowledge")).StatusCode);
        }
        finally
        {
            Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/knowledge/{guide.Id}")).StatusCode);
        }
    }

    [DatabaseFact]
    public async Task Too_many_ai_calls_in_a_minute_get_429()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("limit");
        var car = await CreateCivicAsync(client);

        var codes = new List<HttpStatusCode>();
        for (var i = 0; i <= DatabaseApiFactory.AiRateLimit; i++)
        {
            codes.Add((await client.GetAsync($"/api/vehicles/{car.Id}/insights?explain=true")).StatusCode);
        }

        Assert.All(codes.Take(DatabaseApiFactory.AiRateLimit), c => Assert.Equal(HttpStatusCode.OK, c));
        Assert.Equal(HttpStatusCode.TooManyRequests, codes[^1]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"/api/vehicles/{car.Id}/insights")).StatusCode); // facts only: never limited
    }
}
