using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Piston.Api.IntegrationTests.Infrastructure;
using Piston.Contracts.Documents;
using Piston.Contracts.Records;
using Piston.Contracts.Vehicles;

namespace Piston.Api.IntegrationTests;

/// <summary>Phase 3 end to end: records, cost summary (with its cache), timeline and documents on real Postgres.</summary>
[Collection(DatabaseCollection.Name)]
public class VehicleHistoryTests(DatabaseApiFactory factory)
{
    private static readonly CreateVehicleRequest Civic =
        new("Honda", "Civic", 2018, "Oriel", "LEB-18-7788", FuelType.Petrol, Transmission.Automatic, "Grey", 60_000);

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(TestJson.Options))!;

    private static async Task<VehicleResponse> CreateCivicAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/vehicles", Civic, TestJson.Options);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<VehicleResponse>(response);
    }

    private static async Task<FuelEntryResponse> AddFuelAsync(HttpClient client, Guid car, DateOnly date, int km, decimal litres, decimal price, bool full)
    {
        var response = await client.PostAsJsonAsync($"/api/vehicles/{car}/fuel", new FuelEntryRequest(date, km, litres, price, full), TestJson.Options);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadAsync<FuelEntryResponse>(response);
    }

    [DatabaseFact]
    public async Task A_full_history_gives_correct_km_per_litre_and_cost_per_km()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("civic");
        var car = await CreateCivicAsync(client);

        await AddFuelAsync(client, car.Id, new DateOnly(2026, 10, 1), 60_000, 40, 11_200, full: true);
        await AddFuelAsync(client, car.Id, new DateOnly(2026, 11, 3), 60_300, 20, 5_600, full: false);
        await AddFuelAsync(client, car.Id, new DateOnly(2026, 11, 9), 60_600, 25, 7_000, full: true);
        var service = await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/services", new ServiceRecordRequest(
            new DateOnly(2026, 11, 10), 60_620, ServiceType.Maintenance, ServiceCategory.Oil, "Oil change", null, "ABC Motors", 1_500,
            [new ServiceItemRequest("Engine oil 4L", "Shell", 1, 7_000)]), TestJson.Options);
        var expense = await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/expenses",
            new ExpenseRequest(new DateOnly(2026, 11, 11), ExpenseCategory.Washing, 700), TestJson.Options);

        var summary = (await client.GetFromJsonAsync<CostSummaryResponse>($"/api/vehicles/{car.Id}/cost-summary", TestJson.Options))!;
        var vehicle = (await client.GetFromJsonAsync<VehicleResponse>($"/api/vehicles/{car.Id}", TestJson.Options))!;

        Assert.Equal(HttpStatusCode.Created, service.StatusCode);
        Assert.Equal(HttpStatusCode.Created, expense.StatusCode);
        Assert.Equal(13.33m, summary.FuelEconomy.KmPerLitre);  // 600 km / 45 L
        Assert.Equal(21m, summary.FuelEconomy.CostPerKm);      // 12,600 / 600
        Assert.Equal(33_000m, summary.TotalCost);              // 23,800 + 8,500 + 700
        Assert.Equal(620, summary.DistanceKm);
        Assert.Equal(53.23m, summary.CostPerKm);               // 33,000 / 620
        Assert.Equal(60_620, vehicle.CurrentOdometerKm);
    }

    [DatabaseFact]
    public async Task Cost_summary_is_cached_until_a_record_changes()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("cache");
        var car = await CreateCivicAsync(client);
        var url = $"/api/vehicles/{car.Id}/cost-summary";

        var first = (await client.GetFromJsonAsync<CostSummaryResponse>(url, TestJson.Options))!;
        var second = (await client.GetFromJsonAsync<CostSummaryResponse>(url, TestJson.Options))!;
        await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/expenses",
            new ExpenseRequest(new DateOnly(2026, 11, 1), ExpenseCategory.Parking, 300), TestJson.Options);
        var afterWrite = (await client.GetFromJsonAsync<CostSummaryResponse>(url, TestJson.Options))!;

        Assert.Equal(first.CalculatedAt, second.CalculatedAt); // served from the cache
        Assert.True(afterWrite.CalculatedAt > first.CalculatedAt); // invalidated by the write
        Assert.Equal(300m, afterWrite.TotalCost);
    }

    [DatabaseFact]
    public async Task Invalid_fuel_is_400_with_field_errors()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("badfuel");
        var car = await CreateCivicAsync(client);

        var response = await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/fuel",
            new FuelEntryRequest(new DateOnly(2026, 11, 1), 60_100, Litres: 0, TotalPrice: -5, IsFullTank: true), TestJson.Options);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Litres", body);
        Assert.Contains("TotalPrice", body);
    }

    [DatabaseFact]
    public async Task A_lower_odometer_reading_is_saved_flagged_and_shown_on_the_timeline()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("rollback");
        var car = await CreateCivicAsync(client);

        var response = await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/odometer", new AddOdometerReadingRequest(41_000), TestJson.Options);
        var reading = await ReadAsync<OdometerReadingResponse>(response);
        var timeline = (await client.GetFromJsonAsync<List<TimelineEntryResponse>>($"/api/vehicles/{car.Id}/timeline", TestJson.Options))!;
        var vehicle = (await client.GetFromJsonAsync<VehicleResponse>($"/api/vehicles/{car.Id}", TestJson.Options))!;

        Assert.True(reading.IsFlagged);
        Assert.Contains(timeline, e => e is { Kind: TimelineEntryKind.Odometer, IsFlagged: true, OdometerKm: 41_000 });
        Assert.Equal(60_000, vehicle.CurrentOdometerKm); // never lowered
    }

    [DatabaseFact]
    public async Task Another_owner_cannot_see_or_change_my_records()
    {
        var (owner, _) = await factory.CreateOwnerClientAsync("rec-a");
        var (stranger, _) = await factory.CreateOwnerClientAsync("rec-b");
        var car = await CreateCivicAsync(owner);
        var fuel = await AddFuelAsync(owner, car.Id, new DateOnly(2026, 11, 1), 60_100, 30, 8_400, full: true);

        var list = await stranger.GetAsync($"/api/vehicles/{car.Id}/fuel");
        var summary = await stranger.GetAsync($"/api/vehicles/{car.Id}/cost-summary");
        var edit = await stranger.PutAsJsonAsync($"/api/records/fuel/{fuel.Id}",
            new FuelEntryRequest(new DateOnly(2026, 11, 1), 60_100, 1, 1, true), TestJson.Options);
        var delete = await stranger.DeleteAsync($"/api/records/fuel/{fuel.Id}");
        var stillThere = (await owner.GetFromJsonAsync<List<FuelEntryResponse>>($"/api/vehicles/{car.Id}/fuel", TestJson.Options))!;

        Assert.Equal(HttpStatusCode.NotFound, list.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, summary.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, edit.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
        Assert.Equal(30m, Assert.Single(stillThere).Litres);
    }

    [DatabaseFact]
    public async Task An_attached_receipt_makes_the_record_document_supported_and_only_the_owner_can_download_it()
    {
        var (owner, _) = await factory.CreateOwnerClientAsync("docs-a");
        var (stranger, _) = await factory.CreateOwnerClientAsync("docs-b");
        var car = await CreateCivicAsync(owner);
        var fuel = await AddFuelAsync(owner, car.Id, new DateOnly(2026, 11, 1), 60_100, 30, 8_400, full: true);

        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent("%PDF-1.7 receipt"u8.ToArray());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "pso-receipt.pdf");
        form.Add(new StringContent(car.Id.ToString()), "vehicleId");
        form.Add(new StringContent("Receipt"), "documentType");
        form.Add(new StringContent("Fuel"), "linkedRecordType");
        form.Add(new StringContent(fuel.Id.ToString()), "linkedRecordId");

        var upload = await owner.PostAsync("/api/documents", form);
        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var document = await ReadAsync<DocumentResponse>(upload);

        var timeline = (await owner.GetFromJsonAsync<List<TimelineEntryResponse>>($"/api/vehicles/{car.Id}/timeline", TestJson.Options))!;
        var link = await owner.GetFromJsonAsync<DocumentDownloadResponse>($"/api/documents/{document.Id}/download", TestJson.Options);
        var strangerLink = await stranger.GetAsync($"/api/documents/{document.Id}/download");

        var fuelEntry = timeline.Single(e => e.RecordId == fuel.Id);
        Assert.Equal(EvidenceLevel.DocumentSupported, fuelEntry.Evidence);
        var storedKey = Assert.Single(factory.Storage.Files.Keys, k => k.Contains($"/{car.Id}/"));
        Assert.Contains(storedKey, link!.Url);
        Assert.EndsWith(".pdf", storedKey);
        Assert.Equal(HttpStatusCode.NotFound, strangerLink.StatusCode);
    }

    [DatabaseFact]
    public async Task Deleting_a_car_removes_it_and_its_records()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("delete");
        var car = await CreateCivicAsync(client);
        await AddFuelAsync(client, car.Id, new DateOnly(2026, 11, 1), 60_100, 30, 8_400, full: true);

        var delete = await client.DeleteAsync($"/api/vehicles/{car.Id}");
        var after = await client.GetAsync($"/api/vehicles/{car.Id}/fuel");

        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, after.StatusCode);
    }

    [DatabaseFact]
    public async Task Owner_can_edit_the_profile_and_status()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("edit");
        var car = await CreateCivicAsync(client);

        var update = await client.PutAsJsonAsync($"/api/vehicles/{car.Id}", new UpdateVehicleRequest("Honda", "Civic", 2018, "RS Turbo",
            "LEB-18-7788", FuelType.Petrol, Transmission.Automatic, "Black", 4_200_000, new DateOnly(2026, 1, 10), "Ali Motors"), TestJson.Options);
        var status = await client.PutAsJsonAsync($"/api/vehicles/{car.Id}/status", new ChangeVehicleStatusRequest(VehicleStatus.ForSale), TestJson.Options);
        var sold = await client.PutAsJsonAsync($"/api/vehicles/{car.Id}/status", new ChangeVehicleStatusRequest(VehicleStatus.Sold), TestJson.Options);

        var updated = await ReadAsync<VehicleResponse>(update);
        Assert.Equal("RS Turbo", updated.Variant);
        Assert.Equal(4_200_000m, updated.PurchasePrice);
        Assert.Equal(VehicleStatus.ForSale, (await ReadAsync<VehicleResponse>(status)).Status);
        Assert.Equal(HttpStatusCode.Conflict, sold.StatusCode); // Sold needs a sale record (Phase 4)
    }
}
