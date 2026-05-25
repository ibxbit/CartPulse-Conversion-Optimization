using CartPulse.Api.Data;
using CartPulse.Api.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace CartPulse.Tests.TestHelpers;

/// <summary>Builds a SQLite-backed AppDbContext bound to a fresh in-memory database.</summary>
public sealed class DbFactory : IDisposable
{
    public SqliteConnection Connection { get; }
    public IFieldEncryptor Encryptor { get; }
    public IPasswordHasher PasswordHasher { get; }

    private readonly DbContextOptions<AppDbContext> _options;

    public DbFactory()
    {
        Connection = new SqliteConnection("DataSource=:memory:");
        Connection.Open();

        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(Connection)
            .Options;

        var config = TestConfig.Build();
        Encryptor = new FieldEncryptor(config);
        PasswordHasher = new PasswordHasher(config);

        using var ctx = CreateContext();
        ctx.Database.EnsureCreated();
    }

    public AppDbContext CreateContext() => new AppDbContext(_options, Encryptor);

    public void Dispose()
    {
        Connection.Dispose();
    }
}

public static class TestConfig
{
    public static IConfiguration Build()
    {
        var dict = new Dictionary<string, string?>
        {
            // Test-only secrets — not on the SecretsValidator weak/placeholder lists.
            ["Encryption:Key"] = "RGV2MzQ1Njc4OTAxMjM0NTY3ODkwMTIzNDU2Nzg5MDE=",
            ["Jwt:Secret"] = "dev-only-cartpulse-jwt-Sg7kQ92mPvN8tLxcJrW3eHyZ4uA1bXfRdMq6",
            ["Jwt:Issuer"] = "CartPulse",
            ["Jwt:Audience"] = "CartPulseClient",
            ["Jwt:AccessTokenMinutes"] = "60",
            ["PasswordPolicy:BcryptWorkFactor"] = "4",
            ["PasswordPolicy:MaxFailedAttempts"] = "5",
            ["PasswordPolicy:LockoutMinutes"] = "15",
            ["PasswordPolicy:MinLength"] = "8",
            ["RateLimit:RequestsPerMinute"] = "120",
            ["RateLimit:WindowSeconds"] = "60",
            ["Server:Timezone"] = "UTC",
            ["Server:TimeFormat"] = "hh:mm:ss tt",
            ["Server:TimeFormatDisplay12h"] = "hh:mm:ss tt",
            ["Reports:MaxChartsPerExport"] = "20",
            ["Reports:MaxFilterRangeDays"] = "90",
            ["Reports:PdfOutputPath"] = Path.Combine(Path.GetTempPath(), "cartpulse-test-reports"),
        };
        return new ConfigurationBuilder().AddInMemoryCollection(dict).Build();
    }
}
