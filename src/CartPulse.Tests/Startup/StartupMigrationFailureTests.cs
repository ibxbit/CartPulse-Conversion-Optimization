using CartPulse.Api.Data;
using CartPulse.Api.Data.Seed;
using CartPulse.Api.Security;
using CartPulse.Shared.Enums;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CartPulse.Tests.Startup;

/// <summary>
/// Unit tests for the startup migration/seed boundary. They exercise the
/// behaviors that <see cref="CartPulse.Api.Program"/> relies on so we can
/// catch a regression where startup silently continues despite a broken DB.
/// </summary>
public class StartupMigrationFailureTests
{
    [Fact]
    public async Task Seed_Throws_WhenDatabaseSchemaIsMissing()
    {
        // Use a SQLite connection that we deliberately do NOT initialize
        // (no EnsureCreated call). Any attempt to seed should bubble an exception.
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(conn)
            .Options;
        await using var ctx = new AppDbContext(options);

        await Assert.ThrowsAnyAsync<Exception>(async () =>
            await InitialSeed.RunAsync(ctx, passwordHasher: null, defaultAdminPassword: null));
    }

    [Fact]
    public async Task Seed_Succeeds_OnFreshlyMigratedDatabase()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(conn)
            .Options;

        await using (var seedCtx = new AppDbContext(options))
        {
            await seedCtx.Database.EnsureCreatedAsync();
            await InitialSeed.RunAsync(seedCtx, passwordHasher: null, defaultAdminPassword: null);
        }

        await using var verifyCtx = new AppDbContext(options);
        var admin = await verifyCtx.Users.SingleAsync(u => u.Role == UserRole.Admin);
        Assert.Equal(InitialSeed.DefaultAdminUsername, admin.Username);
        // No password injected → admin sits in pending sentinel state.
        Assert.Equal(InitialSeed.PendingPasswordHashSentinel, admin.PasswordHash);
    }

    [Fact]
    public async Task Seed_CreatesAnalystUser_WhenAnalystPasswordIsInjected()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(conn)
            .Options;

        var hasher = new PasswordHasher(TestHelpers.TestConfig.Build());
        await using (var seedCtx = new AppDbContext(options))
        {
            await seedCtx.Database.EnsureCreatedAsync();
            await InitialSeed.RunAsync(
                seedCtx,
                hasher,
                defaultAdminPassword: "UnitTestAdmin#Pass-2026",
                defaultAnalystPassword: "UnitTestAnalyst#Pass-2026");
        }

        await using var verifyCtx = new AppDbContext(options);
        var analyst = await verifyCtx.Users.SingleAsync(u => u.Role == UserRole.Analyst);
        Assert.Equal(InitialSeed.DefaultAnalystUsername, analyst.Username);
        Assert.True(analyst.IsActive);
        Assert.True(hasher.Verify("UnitTestAnalyst#Pass-2026", analyst.PasswordHash));
    }

    [Fact]
    public async Task Seed_AnalystAccount_StaysPending_WhenNoPasswordInjected()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(conn)
            .Options;

        await using (var seedCtx = new AppDbContext(options))
        {
            await seedCtx.Database.EnsureCreatedAsync();
            await InitialSeed.RunAsync(seedCtx, passwordHasher: null, defaultAdminPassword: null);
        }

        await using var verifyCtx = new AppDbContext(options);
        var analyst = await verifyCtx.Users.SingleAsync(u => u.Role == UserRole.Analyst);
        // Without a password injection the seed must NOT silently invent one;
        // SecretsValidator would have failed startup anyway, but if it's called
        // directly from tests we expect the pending-hash sentinel.
        Assert.Equal(InitialSeed.PendingPasswordHashSentinel, analyst.PasswordHash);
    }

    [Fact]
    public async Task Seed_HashesAdminPassword_WhenInjected()
    {
        await using var conn = new SqliteConnection("DataSource=:memory:");
        await conn.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlite(conn)
            .Options;

        var hasher = new PasswordHasher(TestHelpers.TestConfig.Build());
        await using (var seedCtx = new AppDbContext(options))
        {
            await seedCtx.Database.EnsureCreatedAsync();
            await InitialSeed.RunAsync(seedCtx, hasher, "UnitTestAdmin#Pass-2026");
        }

        await using var verifyCtx = new AppDbContext(options);
        var admin = await verifyCtx.Users.SingleAsync(u => u.Role == UserRole.Admin);
        Assert.NotEqual(InitialSeed.PendingPasswordHashSentinel, admin.PasswordHash);
        Assert.True(hasher.Verify("UnitTestAdmin#Pass-2026", admin.PasswordHash));
    }
}
