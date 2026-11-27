using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Piston.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Where the integration tests get their database: the separate free Supabase project
/// "piston-test". Set it once with
///   dotnet user-secrets --project tests/Piston.Api.IntegrationTests set "ConnectionStrings:Test" "&lt;session pooler string&gt;"
/// or the PISTON_TEST_DB environment variable (CI). Without it, database tests are skipped.
/// </summary>
public static class TestSettings
{
    public const string JwtKey = "integration-tests-only-signing-key-0123456789abcdef";

    private static readonly Lazy<string?> Connection = new(Load);

    public static string? TestConnectionString => Connection.Value;

    public static bool HasTestDatabase => !string.IsNullOrWhiteSpace(TestConnectionString);

    private static string? Load()
    {
        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(TestSettings).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();

        var test = config["PISTON_TEST_DB"] ?? config.GetConnectionString("Test");
        if (string.IsNullOrWhiteSpace(test))
        {
            return null;
        }

        GuardAgainstMainDatabase(test);
        return test;
    }

    /// <summary>
    /// The fixture empties every table, so it must never point at the real project. Supabase pooler
    /// user names carry the project ref ("postgres.abcd..."), so equal user + host = same project.
    /// </summary>
    private static void GuardAgainstMainDatabase(string test)
    {
        var main = new ConfigurationBuilder().AddUserSecrets("piston-api").Build().GetConnectionString("Default");
        if (string.IsNullOrWhiteSpace(main))
        {
            return;
        }

        var a = new NpgsqlConnectionStringBuilder(test);
        var b = new NpgsqlConnectionStringBuilder(main);
        if (string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase)
            && string.Equals(a.Username, b.Username, StringComparison.Ordinal)
            && string.Equals(a.Database, b.Database, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "ConnectionStrings:Test points at the main Piston database. Use the separate piston-test project: the tests wipe all data.");
        }
    }
}

/// <summary>[Fact] that is skipped (not failed) when no test database is configured.</summary>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public DatabaseFactAttribute()
    {
        if (!TestSettings.HasTestDatabase)
        {
            Skip = "No test database: set ConnectionStrings:Test (user-secrets) or PISTON_TEST_DB.";
        }
    }
}
