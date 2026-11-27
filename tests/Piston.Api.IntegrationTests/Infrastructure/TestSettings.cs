using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Piston.Api.IntegrationTests.Infrastructure;

/// <summary>
/// Which database the integration tests use, in this order:
/// 1. PISTON_TEST_DB environment variable (CI), or ConnectionStrings:Test in this project's user-secrets
///    (a separate, disposable database: it is emptied before the run);
/// 2. otherwise the API's own ConnectionStrings:Default (user-secrets "piston-api"), the main database.
///    That one is never emptied: tests only create and then delete accounts ending in @test.piston.
/// With neither, database tests are skipped.
/// </summary>
public static class TestSettings
{
    public const string JwtKey = "integration-tests-only-signing-key-0123456789abcdef";

    private static readonly Lazy<(string? Connection, bool IsMain)> Settings = new(Load);

    public static string? TestConnectionString => Settings.Value.Connection;

    public static bool HasTestDatabase => !string.IsNullOrWhiteSpace(TestConnectionString);

    /// <summary>True when tests run against the main database (non-destructive mode).</summary>
    public static bool IsMainDatabase => Settings.Value.IsMain;

    private static (string?, bool) Load()
    {
        var testConfig = new ConfigurationBuilder()
            .AddUserSecrets(typeof(TestSettings).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();
        var main = new ConfigurationBuilder().AddUserSecrets("piston-api").Build().GetConnectionString("Default");

        var test = testConfig["PISTON_TEST_DB"] ?? testConfig.GetConnectionString("Test");
        if (string.IsNullOrWhiteSpace(test))
        {
            return string.IsNullOrWhiteSpace(main) ? (null, false) : (main, true);
        }

        return (test, !string.IsNullOrWhiteSpace(main) && SameDatabase(test, main));
    }

    /// <summary>Supabase pooler user names carry the project ref, so equal host + user + db = same project.</summary>
    private static bool SameDatabase(string a, string b)
    {
        var x = new NpgsqlConnectionStringBuilder(a);
        var y = new NpgsqlConnectionStringBuilder(b);
        return string.Equals(x.Host, y.Host, StringComparison.OrdinalIgnoreCase)
            && string.Equals(x.Username, y.Username, StringComparison.Ordinal)
            && string.Equals(x.Database, y.Database, StringComparison.Ordinal);
    }
}

/// <summary>[Fact] that is skipped (not failed) when no database is configured.</summary>
public sealed class DatabaseFactAttribute : FactAttribute
{
    public DatabaseFactAttribute()
    {
        if (!TestSettings.HasTestDatabase)
        {
            Skip = "No database: set ConnectionStrings:Default for the API (user-secrets) or PISTON_TEST_DB.";
        }
    }
}
