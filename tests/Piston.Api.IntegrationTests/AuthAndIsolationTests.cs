using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Piston.Api.IntegrationTests.Infrastructure;
using Piston.Contracts.Auth;
using Piston.Contracts.ReferenceData;
using Piston.Contracts.Vehicles;

namespace Piston.Api.IntegrationTests;

/// <summary>Real HTTP → real API → real Postgres (the piston-test Supabase project).</summary>
[Collection(DatabaseCollection.Name)]
public class AuthAndIsolationTests(DatabaseApiFactory factory)
{
    private static readonly CreateVehicleRequest Cultus =
        new("Suzuki", "Cultus", 2019, "VXL", "LEA-19-1234", FuelType.Petrol, Transmission.Manual, "White", 45_000);

    [DatabaseFact]
    public async Task Register_then_me_returns_the_owner_profile()
    {
        var (client, auth) = await factory.CreateOwnerClientAsync("ayesha");

        var me = await client.GetFromJsonAsync<UserResponse>("/api/auth/me", TestJson.Options);

        Assert.Equal(auth.User.Id, me!.Id);
        Assert.Contains("Owner", me.Roles);
    }

    [DatabaseFact]
    public async Task Registering_the_same_email_twice_is_a_conflict()
    {
        var client = factory.CreateClient();
        var request = new RegisterRequest($"dup.{Guid.NewGuid():N}@test.piston", "testpass123", "Dup", null, false);

        (await client.PostAsJsonAsync("/api/auth/register", request)).EnsureSuccessStatusCode();
        var second = await client.PostAsJsonAsync("/api/auth/register", request);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [DatabaseFact]
    public async Task Login_with_the_wrong_password_is_401()
    {
        var (_, auth) = await factory.CreateOwnerClientAsync("bilal");

        var response = await factory.CreateClient().PostAsJsonAsync("/api/auth/login", new LoginRequest(auth.User.Email, "wrongpass999"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [DatabaseFact]
    public async Task Refresh_rotates_the_token_and_reusing_the_old_one_signs_out_everywhere()
    {
        var (_, auth) = await factory.CreateOwnerClientAsync("sana");
        var anonymous = factory.CreateClient();

        var first = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.RefreshToken));
        var rotated = (await first.Content.ReadFromJsonAsync<AuthResponse>(TestJson.Options))!;
        var reuse = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(auth.RefreshToken));
        var afterReuse = await anonymous.PostAsJsonAsync("/api/auth/refresh", new RefreshRequest(rotated.RefreshToken));

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.NotEqual(auth.RefreshToken, rotated.RefreshToken);
        Assert.Equal(HttpStatusCode.Unauthorized, reuse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, afterReuse.StatusCode); // the whole family was revoked
    }

    [DatabaseFact]
    public async Task Owner_B_cannot_read_owner_As_vehicle()
    {
        var (ownerA, _) = await factory.CreateOwnerClientAsync("owner-a");
        var (ownerB, _) = await factory.CreateOwnerClientAsync("owner-b");

        var created = await ownerA.PostAsJsonAsync("/api/vehicles", Cultus, TestJson.Options);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var vehicle = (await created.Content.ReadFromJsonAsync<VehicleResponse>(TestJson.Options))!;

        var asA = await ownerA.GetAsync($"/api/vehicles/{vehicle.Id}");
        var asB = await ownerB.GetAsync($"/api/vehicles/{vehicle.Id}");
        var listB = await ownerB.GetFromJsonAsync<List<VehicleResponse>>("/api/vehicles", TestJson.Options);

        Assert.Equal(HttpStatusCode.OK, asA.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, asB.StatusCode); // same answer as "does not exist": no leak
        Assert.DoesNotContain(listB!, v => v.Id == vehicle.Id);
    }

    [DatabaseFact]
    public async Task Invalid_vehicle_returns_field_errors()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("validator");

        var response = await client.PostAsJsonAsync("/api/vehicles", Cultus with { Make = "", Year = 1800 }, TestJson.Options);
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Make", body);
        Assert.Contains("Year", body);
    }

    [DatabaseFact]
    public async Task An_admin_cannot_use_owner_endpoints()
    {
        // The seeded admin is signed in, but /api/vehicles needs the Owner role: 403, not 401.
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(DatabaseApiFactory.AdminEmail, DatabaseApiFactory.AdminPassword));
        var admin = (await login.Content.ReadFromJsonAsync<AuthResponse>(TestJson.Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", admin.AccessToken);

        var response = await client.GetAsync("/api/vehicles");

        Assert.Contains("Admin", admin.User.Roles);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [DatabaseFact]
    public async Task A_forged_token_is_rejected()
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiJ4In0.bad");

        var response = await client.GetAsync("/api/vehicles");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [DatabaseFact]
    public async Task Seeded_makes_include_Pakistani_brands()
    {
        var (client, _) = await factory.CreateOwnerClientAsync("makes");

        var makes = await client.GetFromJsonAsync<List<MakeResponse>>("/api/reference/makes", TestJson.Options);

        Assert.Contains(makes!, m => m.Name == "Suzuki" && m.Models.Contains("Alto"));
        Assert.Contains(makes!, m => m.Name == "Changan");
    }

    [DatabaseFact]
    public async Task Database_readiness_check_is_healthy()
    {
        var response = await factory.CreateClient().GetAsync("/health/ready");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
