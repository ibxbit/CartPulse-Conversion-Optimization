using System.Globalization;

namespace CartPulse.Api.Util;

/// <summary>
/// Time-formatting helper used across the API.
///
/// <para>
/// CANONICAL STORAGE FORMAT IS UTC. Every <see cref="DateTime"/> persisted by
/// CartPulse (audit logs, notifications, sessions, reports, etc.) is stored as
/// <see cref="DateTimeKind.Utc"/> in ISO-8601. The 12-hour clock string produced
/// by <see cref="Format12Hour"/> / <see cref="FormatDateAnd12Hour"/> is a
/// PRESENTATION-ONLY rendering for human-facing API responses (e.g. the
/// <c>atDisplay12h</c> field on audit rows). It is NOT a storage format and
/// must NEVER be used as a parseable timestamp.
/// </para>
/// </summary>
public interface ITimeFormatter
{
    /// <summary>IANA time-zone identifier used for the presentation conversion.</summary>
    string TimezoneId { get; }

    /// <summary>The 12-hour .NET format string used by <see cref="Format12Hour"/>.</summary>
    string TimeFormat { get; }

    /// <summary>
    /// Converts a stored UTC instant to the configured server-local zone.
    /// Round-tripping through this is for display only.
    /// </summary>
    DateTime ConvertUtcToServerLocal(DateTime utc);

    /// <summary>Formats <paramref name="utc"/> as a 12-hour wall-clock string in server-local time.</summary>
    string Format12Hour(DateTime utc);

    /// <summary>Formats <paramref name="utc"/> as "yyyy-MM-dd hh:mm:ss tt" in server-local time.</summary>
    string FormatDateAnd12Hour(DateTime utc);
}

public sealed class TimeFormatter : ITimeFormatter
{
    /// <summary>The canonical storage format for every persisted CartPulse timestamp.</summary>
    public const string CanonicalStorageFormat = "UTC ISO-8601";

    /// <summary>Label exposed in API responses to remind clients the *display* string is presentation-only.</summary>
    public const string PresentationFormatLabel = "12-hour server-local";

    private const string DefaultTimeFormat = "hh:mm:ss tt";
    private const string DateFormat = "yyyy-MM-dd";

    private readonly TimeZoneInfo _zone;

    public string TimezoneId { get; }
    public string TimeFormat { get; }

    public TimeFormatter(IConfiguration configuration)
    {
        var configuredZone = configuration["Server:Timezone"] ?? "UTC";
        try
        {
            _zone = TimeZoneInfo.FindSystemTimeZoneById(configuredZone);
            TimezoneId = configuredZone;
        }
        catch (TimeZoneNotFoundException)
        {
            _zone = TimeZoneInfo.Utc;
            TimezoneId = "UTC";
        }
        catch (InvalidTimeZoneException)
        {
            _zone = TimeZoneInfo.Utc;
            TimezoneId = "UTC";
        }

        // Presentation-only format. Either key name accepted; new key
        // (TimeFormatDisplay12h) makes the presentation intent explicit, the old
        // key (TimeFormat) is kept for backwards-compat with existing deployments.
        TimeFormat = configuration["Server:TimeFormatDisplay12h"]
                     ?? configuration["Server:TimeFormat"]
                     ?? DefaultTimeFormat;
        if (string.IsNullOrWhiteSpace(TimeFormat))
        {
            TimeFormat = DefaultTimeFormat;
        }
    }

    public DateTime ConvertUtcToServerLocal(DateTime utc)
    {
        var asUtc = utc.Kind switch
        {
            DateTimeKind.Utc => utc,
            DateTimeKind.Local => utc.ToUniversalTime(),
            _ => DateTime.SpecifyKind(utc, DateTimeKind.Utc)
        };
        return TimeZoneInfo.ConvertTimeFromUtc(asUtc, _zone);
    }

    public string Format12Hour(DateTime utc)
    {
        return ConvertUtcToServerLocal(utc).ToString(TimeFormat, CultureInfo.InvariantCulture);
    }

    public string FormatDateAnd12Hour(DateTime utc)
    {
        var local = ConvertUtcToServerLocal(utc);
        return local.ToString(DateFormat, CultureInfo.InvariantCulture)
               + " "
               + local.ToString(TimeFormat, CultureInfo.InvariantCulture);
    }
}
