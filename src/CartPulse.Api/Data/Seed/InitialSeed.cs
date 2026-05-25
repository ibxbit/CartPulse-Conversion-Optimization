using CartPulse.Api.Models;
using CartPulse.Api.Security;
using CartPulse.Shared.Enums;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Data.Seed;

public static class InitialSeed
{
    public const string DefaultAdminUsername = "admin";
    public const string DefaultAnalystUsername = "analyst";
    public const string PendingPasswordHashSentinel = "PENDING_BCRYPT_REPLACE_VIA_AUTH_MODULE";

    public static async Task RunAsync(
        AppDbContext db,
        IPasswordHasher? passwordHasher = null,
        string? defaultAdminPassword = null,
        string? defaultAnalystPassword = null,
        string? defaultAnalystUsername = null,
        CancellationToken ct = default)
    {
        await SeedRolesAsync(db, ct);
        await SeedAdminAsync(db, passwordHasher, defaultAdminPassword, ct);
        await SeedAnalystAsync(db, passwordHasher, defaultAnalystUsername, defaultAnalystPassword, ct);
        await SeedSampleRulesAsync(db, ct);
        await db.SaveChangesAsync(ct);
    }

    private static async Task SeedSampleRulesAsync(AppDbContext db, CancellationToken ct)
    {
        var hasAny = await db.AbandonmentRules.AnyAsync(ct);
        if (hasAny) return;

        db.AbandonmentRules.Add(new AbandonmentRule
        {
            Name = "High-Value Hesitation",
            Category = AbandonmentCategory.PriceSensitivity,
            CartValueThreshold = 75m,
            IdleSecondsThreshold = 90,
            PageScope = "checkout",
            Operator = "AND",
            Active = true,
            CreatedAtUtc = DateTime.UtcNow,
            UpdatedAtUtc = DateTime.UtcNow
        });
    }

    private static async Task SeedRolesAsync(AppDbContext db, CancellationToken ct)
    {
        var existing = await db.Roles.AsNoTracking()
            .Select(r => r.Code)
            .ToListAsync(ct);

        if (!existing.Contains(UserRole.Admin))
        {
            db.Roles.Add(new Role
            {
                Code = UserRole.Admin,
                Name = "Administrator",
                Description = "Full authority over CartPulse configuration, users, rules, and merchandising."
            });
        }

        if (!existing.Contains(UserRole.Analyst))
        {
            db.Roles.Add(new Role
            {
                Code = UserRole.Analyst,
                Name = "Analyst",
                Description = "Read-focused access to dashboards, reports, and intervention performance."
            });
        }
    }

    private static async Task SeedAdminAsync(
        AppDbContext db,
        IPasswordHasher? passwordHasher,
        string? defaultAdminPassword,
        CancellationToken ct)
    {
        var admin = await db.Users.FirstOrDefaultAsync(u => u.Role == UserRole.Admin, ct);

        // The hardcoded committed fallback was removed (was rejected by the secrets audit).
        // If no password was injected, leave the admin in a "pending" state — the
        // application's secrets validator should already have refused to start in that
        // case, so this branch is reached only when the seed is invoked directly from
        // tests with a deliberately-null password.
        if (admin is null)
        {
            string hash;
            if (passwordHasher is null || string.IsNullOrEmpty(defaultAdminPassword))
            {
                hash = PendingPasswordHashSentinel;
            }
            else
            {
                hash = passwordHasher.Hash(defaultAdminPassword);
            }

            db.Users.Add(new User
            {
                Username = DefaultAdminUsername,
                PasswordHash = hash,
                Role = UserRole.Admin,
                IsActive = true
            });
            return;
        }

        // Refresh the bootstrap admin credential whenever the current hash
        // does not verify against the supplied password. This covers two cases:
        //   * the previous boot left the sentinel placeholder, and
        //   * the operator rotated `Auth__DefaultAdminPassword` against a
        //     volume that still carries the old bcrypt hash.
        // Without this re-sync, a stale `cartpulse-data` volume silently
        // pins login to whatever password was injected on the very first boot.
        if (passwordHasher is not null
            && !string.IsNullOrEmpty(defaultAdminPassword)
            && !passwordHasher.Verify(defaultAdminPassword, admin.PasswordHash))
        {
            admin.PasswordHash = passwordHasher.Hash(defaultAdminPassword);
            admin.FailedLoginCount = 0;
            admin.LockedUntilUtc = null;
            admin.IsActive = true;
            admin.UpdatedAtUtc = DateTime.UtcNow;
        }
    }

    /// <summary>
    /// Seeds (or refreshes) the demo Analyst account. Behaves identically to
    /// <see cref="SeedAdminAsync"/>: no committed password fallback ever lands
    /// on disk — when no password is injected the account is created with the
    /// pending-hash sentinel so it cannot authenticate until a real value is
    /// supplied. This keeps the README's "demo credentials for every role"
    /// promise without violating the SecretsValidator gate.
    /// </summary>
    private static async Task SeedAnalystAsync(
        AppDbContext db,
        IPasswordHasher? passwordHasher,
        string? defaultAnalystUsername,
        string? defaultAnalystPassword,
        CancellationToken ct)
    {
        var username = string.IsNullOrWhiteSpace(defaultAnalystUsername)
            ? DefaultAnalystUsername
            : defaultAnalystUsername.Trim();

        var analyst = await db.Users.FirstOrDefaultAsync(
            u => u.Username == username && u.Role == UserRole.Analyst,
            ct);

        if (analyst is null)
        {
            string hash;
            if (passwordHasher is null || string.IsNullOrEmpty(defaultAnalystPassword))
            {
                hash = PendingPasswordHashSentinel;
            }
            else
            {
                hash = passwordHasher.Hash(defaultAnalystPassword);
            }

            db.Users.Add(new User
            {
                Username = username,
                PasswordHash = hash,
                Role = UserRole.Analyst,
                IsActive = true
            });
            return;
        }

        // Same refresh contract as SeedAdminAsync — re-sync the analyst hash
        // whenever the supplied password fails to verify against what is
        // already on disk, so the seeded demo credential stays usable across
        // env-var rotations against a persistent volume.
        if (passwordHasher is not null
            && !string.IsNullOrEmpty(defaultAnalystPassword)
            && !passwordHasher.Verify(defaultAnalystPassword, analyst.PasswordHash))
        {
            analyst.PasswordHash = passwordHasher.Hash(defaultAnalystPassword);
            analyst.FailedLoginCount = 0;
            analyst.LockedUntilUtc = null;
            analyst.IsActive = true;
            analyst.UpdatedAtUtc = DateTime.UtcNow;
        }
    }
}
