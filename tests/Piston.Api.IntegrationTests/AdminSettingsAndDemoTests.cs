using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Piston.Api.IntegrationTests.Infrastructure;
using Piston.Contracts.Admin;
using Piston.Contracts.Auth;
using Piston.Contracts.Records;
using Piston.Contracts.ReferenceData;
using Piston.Contracts.Vehicles;
using Piston.Infrastructure.Identity;
using Piston.Infrastructure.Options;
using Piston.Infrastructure.Persistence;
using MsOptions = Microsoft.Extensions.Options.Options;

namespace Piston.Api.IntegrationTests;

/// <summary>Phase 7 additions: admin endpoints, profile editing, odometer corrections and the demo account.</summary>
[Collection(DatabaseCollection.Name)]
public class AdminSettingsAndDemoTests(DatabaseApiFactory factory)
{
    private static readonly CreateVehicleRequest Civic =
        new("Honda", "Civic", 2018, "Oriel", "LEA-18-1111", FuelType.Petrol, Transmission.Automatic, "White", 60_000);

    [DatabaseFact]
    public async Task Owners_cannot_use_admin_endpoints_but_the_admin_sees_every_user()
    {
        var (owner, auth) = await factory.CreateOwnerClientAsync("not-admin");
        var admin = await factory.CreateAdminClientAsync();

        var asOwner = await owner.GetAsync("/api/admin/users");
        var users = await admin.GetFromJsonAsync<List<UserSummaryResponse>>("/api/admin/users", TestJson.Options);

        Assert.Equal(HttpStatusCode.Forbidden, asOwner.StatusCode);
        var row = Assert.Single(users!, u => u.Id == auth.User.Id);
        Assert.Contains("Owner", row.Roles);
    }

    [DatabaseFact]
    public async Task A_make_added_by_the_admin_appears_in_every_owners_pick_list_until_deleted()
    {
        var admin = await factory.CreateAdminClientAsync();
        var (owner, _) = await factory.CreateOwnerClientAsync("picker");
        var name = $"Testmake {Guid.NewGuid():N}"[..20];

        var added = await admin.PostAsJsonAsync("/api/admin/makes", new SaveMakeRequest(name, ["One", "Two"]), TestJson.Options);
        var makes = await owner.GetFromJsonAsync<List<MakeResponse>>("/api/reference/makes", TestJson.Options);
        var make = Assert.Single(makes!, m => m.Name == name);
        var duplicate = await admin.PostAsJsonAsync("/api/admin/makes", new SaveMakeRequest(name.ToUpperInvariant(), []), TestJson.Options);
        var ownerAdds = await owner.PostAsJsonAsync("/api/admin/makes", new SaveMakeRequest("Nope", []), TestJson.Options);
        var deleted = await admin.DeleteAsync($"/api/admin/makes/{make.Id}");
        var after = await owner.GetFromJsonAsync<List<MakeResponse>>("/api/reference/makes", TestJson.Options);

        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Equal(["One", "Two"], make.Models);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, ownerAdds.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        Assert.DoesNotContain(after!, m => m.Name == name);
    }

    [DatabaseFact]
    public async Task An_owner_can_edit_their_own_profile()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("profile");

        var response = await client.PutAsJsonAsync("/api/auth/me", new UpdateProfileRequest("Profile Renamed", "Karachi", true), TestJson.Options);
        var me = await client.GetFromJsonAsync<UserResponse>("/api/auth/me", TestJson.Options);
        var invalid = await client.PutAsJsonAsync("/api/auth/me", new UpdateProfileRequest("", null, false), TestJson.Options);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(("Profile Renamed", "Karachi", true), (me!.DisplayName, me.City, me.IsReseller));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [DatabaseFact]
    public async Task Correcting_an_odometer_typo_unflags_the_history_and_only_the_owner_can_do_it()
    {
        var (owner, _) = await factory.CreateOwnerClientAsync("odo-owner");
        var (stranger, _) = await factory.CreateOwnerClientAsync("odo-stranger");
        var car = (await (await owner.PostAsJsonAsync("/api/vehicles", Civic, TestJson.Options)).Content.ReadFromJsonAsync<VehicleResponse>(TestJson.Options))!;
        // Taken now, i.e. after the reading the car got when it was added (60,000 km).
        var typo = await Add(owner, car.Id, 96_000);
        await Add(owner, car.Id, 61_000);

        var byStranger = await stranger.PutAsJsonAsync($"/api/records/odometer/{typo.Id}", new AddOdometerReadingRequest(60_500), TestJson.Options);
        var fixedUp = await owner.PutAsJsonAsync($"/api/records/odometer/{typo.Id}", new AddOdometerReadingRequest(60_500), TestJson.Options);
        var history = await owner.GetFromJsonAsync<List<OdometerReadingResponse>>($"/api/vehicles/{car.Id}/odometer", TestJson.Options);
        var reloaded = await owner.GetFromJsonAsync<VehicleResponse>($"/api/vehicles/{car.Id}", TestJson.Options);

        Assert.Equal(HttpStatusCode.NotFound, byStranger.StatusCode);
        Assert.Equal(HttpStatusCode.OK, fixedUp.StatusCode);
        Assert.All(history!, r => Assert.False(r.IsFlagged));
        Assert.Equal(61_000, reloaded!.CurrentOdometerKm);
    }

    [DatabaseFact]
    public async Task The_demo_account_is_created_once_with_three_cars()
    {
        var email = $"demo.{Guid.NewGuid():N}@{DatabaseApiFactory.TestEmailDomain}";
        const string password = "demoPass123";

        Assert.True(await RunDemoSeederAsync(email, password));
        Assert.False(await RunDemoSeederAsync(email, password)); // second start: nothing happens

        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        var auth = (await login.Content.ReadFromJsonAsync<AuthResponse>(TestJson.Options))!;
        client.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", auth.AccessToken);
        var cars = await client.GetFromJsonAsync<List<VehicleResponse>>("/api/vehicles", TestJson.Options);

        Assert.Equal(3, cars!.Count);
        Assert.Equal(
            [VehicleStatus.InPreparation, VehicleStatus.AvailableForRent, VehicleStatus.Sold],
            cars.Select(c => c.Status).Order().ToArray());
        foreach (var car in cars)
        {
            var readings = await client.GetFromJsonAsync<List<OdometerReadingResponse>>($"/api/vehicles/{car.Id}/odometer", TestJson.Options);
            Assert.All(readings!, r => Assert.False(r.IsFlagged)); // the demo history is consistent
        }
    }

    private async Task<bool> RunDemoSeederAsync(string email, string password)
    {
        await using var scope = factory.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var seeder = new DemoDataSeeder(
            services.GetRequiredService<PistonDbContext>(),
            services.GetRequiredService<UserManager<AppUser>>(),
            MsOptions.Create(new SeedOptions { DemoData = true, DemoEmail = email, DemoPassword = password }),
            TimeProvider.System,
            NullLogger<DemoDataSeeder>.Instance);
        return await seeder.SeedAsync();
    }

    private static async Task<OdometerReadingResponse> Add(HttpClient client, Guid vehicleId, int km)
    {
        var response = await client.PostAsJsonAsync($"/api/vehicles/{vehicleId}/odometer", new AddOdometerReadingRequest(km), TestJson.Options);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<OdometerReadingResponse>(TestJson.Options))!;
    }
}
