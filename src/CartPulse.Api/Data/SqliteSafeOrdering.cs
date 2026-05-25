using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Data;

/// <summary>
/// EF Core's SQLite provider stores <see cref="decimal"/> values as TEXT and
/// therefore cannot ORDER/aggregate them server-side. SQL Server has no such
/// limitation. This helper centralizes the workaround so call sites stay
/// readable and the production-path query plan on SQL Server is unchanged.
/// </summary>
internal static class SqliteSafeOrdering
{
    public static bool IsSqlite(this DbContext db) =>
        db.Database.ProviderName?.Contains("Sqlite", System.StringComparison.OrdinalIgnoreCase) == true;
}
