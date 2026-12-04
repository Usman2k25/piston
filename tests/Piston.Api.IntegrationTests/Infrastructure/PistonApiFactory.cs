using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Piston.Application.Common;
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
/// The API against a real Supabase database. One instance is shared by all database tests.
/// Before the tests: apply migrations and seed roles and reference data. Then:
/// - separate test database: empty every table first (a clean slate);
/// - the main database (shared): never empty anything; only the accounts the tests create
///   (emails ending in <see cref="TestEmailDomain"/>) are deleted before and after the run.
/// </summary>
public sealed class DatabaseApiFactory : PistonApiFactory, IAsyncLifetime
{
    public const string TestEmailDomain = "test.piston";
    public const string AdminEmail = "admin@" + TestEmailDomain;

    /// <summary>Random per run, so no fixed admin password ever exists in a real database.</summary>
    public static readonly string AdminPassword = "A1" + Guid.NewGuid().ToString("N");

    protected override string ConnectionString => TestSettings.TestConnectionString ?? string.Empty;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("Seed:AdminEmail", AdminEmail);
        builder.UseSetting("Seed:AdminPassword", AdminPassword);

        builder.UseSetting("RateLimits:AiPerUserPerMinute", AiRateLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));

        // Files go to memory, never to the real Supabase bucket; the AI model is a scripted fake (no Groq calls).
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IFileStorage>();
            services.AddSingleton<IFileStorage>(Storage);
            services.RemoveAll<Application.Ai.IAiChatService>();
            services.AddSingleton<Application.Ai.IAiChatService>(Ai);
        });
    }

    /// <summary>AI calls per user per minute in tests (low, so the limiter can be tested quickly).</summary>
    public const int AiRateLimit = 8;

    public InMemoryFileStorage Storage { get; } = new();

    public TestAiChatService Ai { get; } = new();

    public async Task InitializeAsync()
    {
        if (!TestSettings.HasTestDatabase)
        {
            return;
        }

        await using var scope = Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PistonDbContext>();
        await db.Database.MigrateAsync();

        if (TestSettings.IsMainDatabase)
        {
            await DeleteTestAccountsAsync(db);
        }
        else
        {
            await EmptyAllTablesAsync(db);
        }

        await Services.InitialiseDatabaseAsync(applyMigrations: false);
    }

    public new async Task DisposeAsync()
    {
        if (TestSettings.HasTestDatabase && TestSettings.IsMainDatabase)
        {
            await using var scope = Services.CreateAsyncScope();
            await DeleteTestAccountsAsync(scope.ServiceProvider.GetRequiredService<PistonDbContext>());
        }

        await base.DisposeAsync();
    }

    /// <summary>
    /// Deletes only the test accounts. Their vehicles, records, customers and tokens go with them
    /// (cascade); audit rows have no foreign key, so they are removed explicitly.
    /// </summary>
    private static async Task DeleteTestAccountsAsync(PistonDbContext db)
    {
        const string pattern = "%@" + TestEmailDomain;
        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM "AuditEvents" WHERE "UserId" IN (SELECT "Id" FROM "AspNetUsers" WHERE "Email" LIKE {pattern})
            """);
        // Bookings first: Bookings → Customers is RESTRICT (a renter with history cannot be deleted), which
        // Postgres checks before the Users → Vehicles → Bookings cascade would have removed them.
        await db.Database.ExecuteSqlAsync($"""
            DELETE FROM "RentalBookings" WHERE "CustomerId" IN (
                SELECT c."Id" FROM "Customers" c JOIN "AspNetUsers" u ON u."Id" = c."OwnerId" WHERE u."Email" LIKE {pattern})
            """);
        await db.Database.ExecuteSqlAsync($"""DELETE FROM "AspNetUsers" WHERE "Email" LIKE {pattern}""");
    }

    private static async Task EmptyAllTablesAsync(PistonDbContext db)
    {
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
    }

    /// <summary>A client signed in as the seeded test admin.</summary>
    public async Task<HttpClient> CreateAdminClientAsync()
    {
        var client = CreateClient();
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(AdminEmail, AdminPassword));
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>(TestJson.Options))!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", auth.AccessToken);
        return client;
    }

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
