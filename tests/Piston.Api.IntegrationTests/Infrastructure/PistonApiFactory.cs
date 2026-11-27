using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Piston.Contracts.Auth;
using Piston.Infrastructure;
using Piston.Infrastructure.Persistence;

namespace Piston.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Starts the real API in memory in the "Testing" environment (no user-secrets, so nothing can
/// reach the real database by accident). Without a database: host, Swagger, auth wiring.
/// </summary>
public class PistonApiFactory : WebApplicationFactory<Program>
{
    protected virtual string ConnectionString => string.Empty;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Jwt:Key", TestSettings.JwtKey);
        builder.UseSetting("Database:InitialiseOnStartup", "false"); // the fixture prepares the DB itself
    }
}

/// <summary>
/// The API against the piston-test Supabase project. Before the tests: apply migrations, empty every
/// table, seed roles and reference data. One instance is shared by all database tests.
/// </summary>
public sealed class DatabaseApiFactory : PistonApiFactory, IAsyncLifetime
{
    public const string AdminEmail = "admin@test.piston";
    public const string AdminPassword = "adminpass123";

    protected override string ConnectionString => TestSettings.TestConnectionString ?? string.Empty;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Seed:AdminEmail", AdminEmail);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);
    }

    public async Task InitializeAsync()
    {
        if (!TestSettings.HasTestDatabase)
        {
            return;
        }

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PistonDbContext>();
        await db.Database.MigrateAsync();

        var tables = await db.Database
            .SqlQueryRaw<string>("""
                SELECT quote_ident(tablename) AS "Value" FROM pg_tables
                WHERE schemaname = 'public' AND tablename <> '__EFMigrationsHistory'
                """)
            .ToListAsync();
        if (tables.Count > 0)
        {
            // Table names cannot be SQL parameters; they come from Postgres itself, already quote_ident-ed.
#pragma warning disable EF1002
            await db.Database.ExecuteSqlRawAsync($"TRUNCATE {string.Join(", ", tables)} RESTART IDENTITY CASCADE");
#pragma warning restore EF1002
        }

        await Services.InitialiseDatabaseAsync(applyMigrations: false);
    }

    public new Task DisposeAsync() => base.DisposeAsync().AsTask();

    /// <summary>Registers a fresh owner and returns a client that sends their access token.</summary>
    public async Task<(HttpClient Client, AuthResponse Auth)> CreateOwnerClientAsync(string name)
    {
        var client = CreateClient();
        var email = $"{name}.{Guid.NewGuid():N}@test.piston";
        var response = await client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(email, "testpass123", name, "Lahore", false));
        response.EnsureSuccessStatusCode();

        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(TestJson.Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return (client, auth);
    }
}

[CollectionDefinition(Name)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseApiFactory>
{
    public const string Name = "database";
}

public static class TestJson
{
    public static readonly System.Text.Json.JsonSerializerOptions Options = new(System.Text.Json.JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };
}
