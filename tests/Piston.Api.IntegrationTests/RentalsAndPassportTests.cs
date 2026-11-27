using System.Net;
using System.Net.Http.Json;
using Piston.Api.IntegrationTests.Infrastructure;
using Piston.Contracts.Passports;
using Piston.Contracts.Records;
using Piston.Contracts.Rentals;
using Piston.Contracts.Reselling;
using Piston.Contracts.Vehicles;

namespace Piston.Api.IntegrationTests;

/// <summary>Phase 4 end to end on real Postgres: bookings, payments, sale and profit, passports.</summary>
[Collection(DatabaseCollection.Name)]
public class RentalsAndPassportTests(DatabaseApiFactory factory)
{
    private static readonly CreateVehicleRequest Corolla = new(
        "Toyota", "Corolla", 2019, "Altis", "LEC-19-4455", FuelType.Petrol, Transmission.Automatic, "White", 80_000,
        PurchasePrice: 3_000_000, PurchaseDate: new DateOnly(2026, 5, 1), PurchasedFrom: "Auction");

    private static async Task<T> ReadAsync<T>(HttpResponseMessage response) =>
        (await response.Content.ReadFromJsonAsync<T>(TestJson.Options))!;

    private static async Task<(VehicleResponse Car, CustomerResponse Renter)> SetupAsync(HttpClient client)
    {
        var car = await ReadAsync<VehicleResponse>(await client.PostAsJsonAsync("/api/vehicles", Corolla, TestJson.Options));
        var settings = await client.PutAsJsonAsync($"/api/vehicles/{car.Id}/rental-settings", new RentalSettingsRequest(9_000, 25_000, 1), TestJson.Options);
        Assert.Equal(HttpStatusCode.OK, settings.StatusCode);
        var renter = await client.PostAsJsonAsync("/api/customers", new CustomerRequest("Usman Tariq", "0321-5550000", "35202-7654321-3", "LHR-889900"), TestJson.Options);
        Assert.Equal(HttpStatusCode.Created, renter.StatusCode);
        return (car, await ReadAsync<CustomerResponse>(renter));
    }

    private static Task<HttpResponseMessage> BookAsync(HttpClient client, Guid car, Guid renter, int startDay, int endDay) =>
        client.PostAsJsonAsync("/api/bookings",
            new CreateBookingRequest(car, renter, new DateOnly(2027, 1, startDay), new DateOnly(2027, 1, endDay)), TestJson.Options);

    private static Task<HttpResponseMessage> StepAsync(HttpClient client, Guid booking, string step, object? body = null) =>
        client.PostAsJsonAsync($"/api/bookings/{booking}/{step}", body ?? new { }, TestJson.Options);

    [DatabaseFact]
    public async Task Booking_overlap_is_rejected_and_back_to_back_is_allowed()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("overlap");
        var (car, renter) = await SetupAsync(client);

        var first = await ReadAsync<BookingResponse>(await BookAsync(client, car.Id, renter.Id, 10, 14));
        var confirm = await StepAsync(client, first.Id, "confirm");
        var overlapping = await BookAsync(client, car.Id, renter.Id, 12, 16);
        var backToBack = await BookAsync(client, car.Id, renter.Id, 14, 16);
        var availability = (await client.GetFromJsonAsync<AvailabilityResponse>(
            $"/api/vehicles/{car.Id}/availability?from=2027-01-01&to=2027-02-01", TestJson.Options))!;

        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, overlapping.StatusCode);
        Assert.Contains("booking_overlap", await overlapping.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Created, backToBack.StatusCode);
        Assert.Equal(first.Id, Assert.Single(availability.Blocked).BookingId); // the new one is only Requested
    }

    [DatabaseFact]
    public async Task A_full_rental_feeds_the_odometer_the_ledger_and_the_profit()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("rental");
        var (car, renter) = await SetupAsync(client);
        await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/expenses",
            new ExpenseRequest(new DateOnly(2026, 5, 3), ExpenseCategory.Registration, 50_000), TestJson.Options);

        var booking = await ReadAsync<BookingResponse>(await BookAsync(client, car.Id, renter.Id, 5, 8)); // 3 days × 9,000
        await StepAsync(client, booking.Id, "confirm");
        var checkedOut = await StepAsync(client, booking.Id, "checkout", new CheckOutRequest(80_050, 80, "Clean"));
        var whileRented = (await client.GetFromJsonAsync<VehicleResponse>($"/api/vehicles/{car.Id}", TestJson.Options))!;
        await StepAsync(client, booking.Id, "return", new ReturnRequest(80_700, 60, "Mud on seats", ExtraCharges: 2_000));

        var today = DateOnly.FromDateTime(DateTime.UtcNow.AddHours(5));
        await StepAsync(client, booking.Id, "payments", new PaymentRequest(today, 25_000, PaymentMethod.Cash, PaymentKind.Deposit));
        var earlyClose = await StepAsync(client, booking.Id, "close");
        await StepAsync(client, booking.Id, "payments", new PaymentRequest(today, 29_000, PaymentMethod.BankTransfer, PaymentKind.Rent, "IBFT 42"));
        await StepAsync(client, booking.Id, "payments", new PaymentRequest(today, 25_000, PaymentMethod.Cash, PaymentKind.Refund));
        var closed = await ReadAsync<BookingResponse>(await StepAsync(client, booking.Id, "close"));

        var readings = (await client.GetFromJsonAsync<List<OdometerReadingResponse>>($"/api/vehicles/{car.Id}/odometer", TestJson.Options))!;
        var after = (await client.GetFromJsonAsync<VehicleResponse>($"/api/vehicles/{car.Id}", TestJson.Options))!;
        var sale = await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/sale", new RecordSaleRequest(3_200_000, today, "Hamza"), TestJson.Options);
        var profit = (await client.GetFromJsonAsync<VehicleProfitResponse>($"/api/vehicles/{car.Id}/profit", TestJson.Options))!;
        var portfolio = (await client.GetFromJsonAsync<PortfolioResponse>("/api/portfolio", TestJson.Options))!;
        var agreement = await client.GetAsync($"/api/bookings/{booking.Id}/agreement.pdf");

        Assert.Equal(HttpStatusCode.OK, checkedOut.StatusCode);
        Assert.Equal(VehicleStatus.Rented, whileRented.Status);
        Assert.Equal(HttpStatusCode.Conflict, earlyClose.StatusCode);       // 29,000 still due
        Assert.Equal(BookingStatus.Closed, closed.Status);
        Assert.Equal(29_000m, closed.Income);                                 // deposit returned in full
        Assert.Equal(0m, closed.DepositHeld);
        Assert.Contains(readings, r => r.Source == OdometerSource.RentalOut && r.ReadingKm == 80_050);
        Assert.Contains(readings, r => r.Source == OdometerSource.RentalReturn && r.ReadingKm == 80_700);
        Assert.Equal(VehicleStatus.AvailableForRent, after.Status);
        Assert.Equal(80_700, after.CurrentOdometerKm);
        Assert.Equal(HttpStatusCode.OK, sale.StatusCode);
        Assert.Equal(179_000m, profit.Profit);                                // 3,200,000 + 29,000 − 3,000,000 − 50,000
        Assert.True(profit.IsRealised);
        Assert.Equal(179_000m, portfolio.RealisedProfit);
        Assert.Equal(HttpStatusCode.OK, agreement.StatusCode);
        Assert.Equal("application/pdf", agreement.Content.Headers.ContentType?.MediaType);
        Assert.StartsWith("%PDF", System.Text.Encoding.ASCII.GetString(await agreement.Content.ReadAsByteArrayAsync())[..4]);
    }

    [DatabaseFact]
    public async Task Another_owners_booking_and_customer_are_404()
    {
        var (owner, _) = await factory.CreateOwnerClientAsync("renter-a");
        var (stranger, _) = await factory.CreateOwnerClientAsync("renter-b");
        var (car, renter) = await SetupAsync(owner);
        var booking = await ReadAsync<BookingResponse>(await BookAsync(owner, car.Id, renter.Id, 20, 22));

        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/bookings/{booking.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await StepAsync(stranger, booking.Id, "cancel")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/customers/{renter.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await BookAsync(stranger, car.Id, renter.Id, 25, 27)).StatusCode);
    }

    [DatabaseFact]
    public async Task A_passport_is_public_until_revoked_then_404()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("passport");
        var (car, _) = await SetupAsync(client);
        var anonymous = factory.CreateClient();

        var created = await client.PostAsJsonAsync($"/api/vehicles/{car.Id}/passports",
            new CreatePassportRequest([PassportSection.Profile, PassportSection.OwnershipCosts]), TestJson.Options);
        var share = await ReadAsync<CreatedPassportResponse>(created);
        var publicView = await anonymous.GetAsync($"/api/public/passports/{share.Token}");
        var view = await ReadAsync<PublicPassportResponse>(publicView);
        var pdf = await anonymous.GetAsync($"/api/public/passports/{share.Token}/pdf");

        var revoke = await client.DeleteAsync($"/api/passports/{share.Share.Id}");
        var afterRevoke = await anonymous.GetAsync($"/api/public/passports/{share.Token}");
        var pdfAfterRevoke = await anonymous.GetAsync($"/api/public/passports/{share.Token}/pdf");
        var list = (await client.GetFromJsonAsync<List<PassportShareResponse>>($"/api/vehicles/{car.Id}/passports", TestJson.Options))!;

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.OK, publicView.StatusCode);
        Assert.Equal("LEC-19-4455", view.Vehicle?.RegistrationNo);
        Assert.NotNull(view.Costs);
        Assert.Null(view.Services);                                     // not shared
        Assert.DoesNotContain("3000000", await publicView.Content.ReadAsStringAsync()); // purchase price stays private
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
        Assert.Equal(HttpStatusCode.NoContent, revoke.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, afterRevoke.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, pdfAfterRevoke.StatusCode);
        Assert.Equal(PassportState.Revoked, Assert.Single(list).State);
    }

    [DatabaseFact]
    public async Task A_customer_with_bookings_cannot_be_deleted()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("custdel");
        var (car, renter) = await SetupAsync(client);
        await BookAsync(client, car.Id, renter.Id, 3, 5);
        var spare = await ReadAsync<CustomerResponse>(await client.PostAsJsonAsync("/api/customers", new CustomerRequest("No Bookings", "0300-0000000"), TestJson.Options));

        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync($"/api/customers/{renter.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/api/customers/{spare.Id}")).StatusCode);
    }
}
