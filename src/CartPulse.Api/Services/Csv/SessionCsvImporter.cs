using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Recommendations;
using CartPulse.Api.Services.Rules;
using CartPulse.Api.Services.Sessions;
using CartPulse.Shared.Dtos.Products;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Csv;

public interface ISessionCsvImporter
{
    public const int MaxRows = 2000;
    public const char ListSeparator = '|';

    Task<ImportResult> ImportAsync(Stream csvStream, CancellationToken ct);
}

public sealed class SessionCsvImporter : ISessionCsvImporter
{
    private static readonly string[] RequiredHeaders =
    {
        "VisitorId",
        "Timestamp",
        "PagesViewed",
        "CartAdditions",
        "CartRemovals",
        "DwellTimePerPage",
        "ExitPage"
    };

    private readonly AppDbContext _db;
    private readonly IFunnelStageClassifier _classifier;
    private readonly IRuleEvaluator _ruleEvaluator;
    private readonly IPopularityRanker _popularityRanker;

    public SessionCsvImporter(
        AppDbContext db,
        IFunnelStageClassifier classifier,
        IRuleEvaluator ruleEvaluator,
        IPopularityRanker popularityRanker)
    {
        _db = db;
        _classifier = classifier;
        _ruleEvaluator = ruleEvaluator;
        _popularityRanker = popularityRanker;
    }

    public async Task<ImportResult> ImportAsync(Stream csvStream, CancellationToken ct)
    {
        var result = new ImportResult();

        var records = ReadRecords(csvStream);
        if (records.Count == 0)
        {
            result.Errors.Add(new ImportError { Row = 0, Field = "file", Message = "CSV file is empty." });
            return result;
        }

        var headerIndex = MapHeader(records[0]);
        var missing = RequiredHeaders.Where(h => !headerIndex.ContainsKey(h)).ToList();
        if (missing.Count > 0)
        {
            result.Errors.Add(new ImportError
            {
                Row = 1,
                Field = string.Join(",", missing),
                Message = "Missing required header columns."
            });
            return result;
        }

        var dataRows = records.Skip(1).ToList();
        result.TotalRows = dataRows.Count;

        if (dataRows.Count > ISessionCsvImporter.MaxRows)
        {
            result.Errors.Add(new ImportError
            {
                Row = 0,
                Field = "file",
                Message = $"Row count {dataRows.Count} exceeds maximum allowed {ISessionCsvImporter.MaxRows}."
            });
            return result;
        }

        var pending = new Dictionary<(string VisitorId, DateTime TimestampUtc), ParsedSession>();

        for (var i = 0; i < dataRows.Count; i++)
        {
            var rowNum = i + 2;
            var row = dataRows[i];

            if (row.Count == 0 || row.All(string.IsNullOrWhiteSpace))
            {
                result.Skipped++;
                continue;
            }

            var (parsed, errors) = ValidateRow(rowNum, row, headerIndex);
            if (errors.Count > 0)
            {
                result.Errors.AddRange(errors);
                result.Skipped++;
                continue;
            }

            var key = (parsed!.VisitorId, parsed.TimestampUtc);
            if (pending.ContainsKey(key))
            {
                result.Errors.Add(new ImportError
                {
                    Row = rowNum,
                    Field = "VisitorId+Timestamp",
                    Message = $"Duplicate session key '{parsed.VisitorId}@{parsed.TimestampUtc:O}' within file; first occurrence kept."
                });
                result.Skipped++;
                continue;
            }

            pending[key] = parsed;
        }

        if (pending.Count == 0)
        {
            return result;
        }

        var visitorIds = pending.Keys.Select(k => k.VisitorId).Distinct().ToList();
        var minTs = pending.Keys.Min(k => k.TimestampUtc);
        var maxTs = pending.Keys.Max(k => k.TimestampUtc);

        var existing = await _db.Sessions
            .Include(s => s.PageViews)
            .Where(s => visitorIds.Contains(s.VisitorId)
                        && s.TimestampUtc >= minTs
                        && s.TimestampUtc <= maxTs)
            .ToListAsync(ct);

        var existingMap = existing.ToDictionary(s => (s.VisitorId, s.TimestampUtc));

        var nowUtc = DateTime.UtcNow;
        var touchedSessionIds = new List<Guid>();
        foreach (var (key, parsed) in pending)
        {
            var deepest = _classifier.ClassifyDeepest(parsed.Pages, parsed.CartAdditions, parsed.ExitPage);
            var totalDwell = parsed.DwellSeconds.Sum();
            var fingerprint = ComputeFingerprint(parsed);

            if (existingMap.TryGetValue(key, out var session))
            {
                session.CartAdditions = parsed.CartAdditions;
                session.CartRemovals = parsed.CartRemovals;
                session.TotalDwellSeconds = totalDwell;
                session.ExitPage = parsed.ExitPage;
                session.DeepestStageReached = deepest;
                session.BehavioralFingerprint = fingerprint;

                _db.SessionPageViews.RemoveRange(session.PageViews);
                session.PageViews.Clear();
                AppendPageViews(session, parsed, nowUtc);

                touchedSessionIds.Add(session.Id);
                result.Updated++;
            }
            else
            {
                var newSession = new Session
                {
                    VisitorId = parsed.VisitorId,
                    TimestampUtc = parsed.TimestampUtc,
                    CartAdditions = parsed.CartAdditions,
                    CartRemovals = parsed.CartRemovals,
                    CartValueUsd = 0m,
                    TotalDwellSeconds = totalDwell,
                    ExitPage = parsed.ExitPage,
                    DeepestStageReached = deepest,
                    BehavioralFingerprint = fingerprint,
                    CreatedAtUtc = nowUtc
                };
                AppendPageViews(newSession, parsed, nowUtc);
                _db.Sessions.Add(newSession);
                touchedSessionIds.Add(newSession.Id);
                result.Inserted++;
            }
        }

        await _db.SaveChangesAsync(ct);

        if (touchedSessionIds.Count > 0)
        {
            await _ruleEvaluator.EvaluateAsync(touchedSessionIds, ct);
            await _popularityRanker.RecomputeAsync(ct);
        }

        return result;
    }

    private static void AppendPageViews(Session session, ParsedSession parsed, DateTime nowUtc)
    {
        for (var i = 0; i < parsed.Pages.Count; i++)
        {
            var dwell = i < parsed.DwellSeconds.Count ? parsed.DwellSeconds[i] : 0;
            session.PageViews.Add(new SessionPageView
            {
                PageUrl = parsed.Pages[i],
                SequenceNumber = i + 1,
                DwellSeconds = dwell,
                EnteredAtUtc = nowUtc
            });
        }
    }

    private static (ParsedSession? parsed, List<ImportError> errors) ValidateRow(
        int rowNum,
        List<string> row,
        IReadOnlyDictionary<string, int> headerIndex)
    {
        var errors = new List<ImportError>();

        var visitorId = GetField(row, headerIndex, "VisitorId")?.Trim();
        var timestampRaw = GetField(row, headerIndex, "Timestamp");
        var pagesRaw = GetField(row, headerIndex, "PagesViewed");
        var cartAddsRaw = GetField(row, headerIndex, "CartAdditions");
        var cartRemRaw = GetField(row, headerIndex, "CartRemovals");
        var dwellRaw = GetField(row, headerIndex, "DwellTimePerPage");
        var exitPage = GetField(row, headerIndex, "ExitPage")?.Trim() ?? string.Empty;

        if (string.IsNullOrWhiteSpace(visitorId))
        {
            errors.Add(Err(rowNum, "VisitorId", "VisitorId is required."));
        }
        else if (visitorId.Length > 128)
        {
            errors.Add(Err(rowNum, "VisitorId", "VisitorId exceeds 128 characters."));
        }

        if (!TryParseTimestamp(timestampRaw, out var timestampUtc))
        {
            errors.Add(Err(rowNum, "Timestamp", "Timestamp must be ISO-8601 (e.g., 2024-01-15T13:45:00Z)."));
        }

        if (!TryParseInt(cartAddsRaw, out var cartAdditions) || cartAdditions < 0)
        {
            errors.Add(Err(rowNum, "CartAdditions", "CartAdditions must be a non-negative integer."));
        }

        if (!TryParseInt(cartRemRaw, out var cartRemovals) || cartRemovals < 0)
        {
            errors.Add(Err(rowNum, "CartRemovals", "CartRemovals must be a non-negative integer."));
        }

        var pages = SplitList(pagesRaw);
        var dwellTimes = new List<int>();
        if (!string.IsNullOrWhiteSpace(dwellRaw))
        {
            foreach (var token in dwellRaw.Split(ISessionCsvImporter.ListSeparator, StringSplitOptions.None))
            {
                if (string.IsNullOrWhiteSpace(token))
                {
                    dwellTimes.Add(0);
                    continue;
                }
                if (!int.TryParse(token.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) || seconds < 0)
                {
                    errors.Add(Err(rowNum, "DwellTimePerPage", $"Invalid dwell value '{token}'; must be non-negative integer."));
                    dwellTimes = null!;
                    break;
                }
                dwellTimes.Add(seconds);
            }
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        if (exitPage.Length > 512)
        {
            errors.Add(Err(rowNum, "ExitPage", "ExitPage exceeds 512 characters."));
            return (null, errors);
        }

        return (new ParsedSession(
            visitorId!,
            timestampUtc,
            pages,
            dwellTimes ?? new List<int>(),
            cartAdditions,
            cartRemovals,
            exitPage), errors);
    }

    private static List<string> SplitList(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return new List<string>();
        return raw
            .Split(ISessionCsvImporter.ListSeparator, StringSplitOptions.None)
            .Select(s => s.Trim())
            .Where(s => s.Length > 0)
            .ToList();
    }

    private static bool TryParseTimestamp(string? raw, out DateTime utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (!DateTime.TryParse(
                raw.Trim(),
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                out var parsed))
        {
            return false;
        }
        utc = DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        return true;
    }

    private static bool TryParseInt(string? raw, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        return int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static string? GetField(List<string> row, IReadOnlyDictionary<string, int> headerIndex, string column)
    {
        if (!headerIndex.TryGetValue(column, out var idx) || idx >= row.Count) return null;
        return row[idx];
    }

    private static ImportError Err(int row, string field, string message) =>
        new() { Row = row, Field = field, Message = message };

    private static Dictionary<string, int> MapHeader(List<string> header)
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < header.Count; i++)
        {
            var name = header[i]?.Trim();
            if (!string.IsNullOrEmpty(name) && !map.ContainsKey(name))
            {
                map[name] = i;
            }
        }
        return map;
    }

    private static List<List<string>> ReadRecords(Stream stream)
    {
        using var reader = new StreamReader(
            stream,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: true,
            leaveOpen: true);
        var content = reader.ReadToEnd();
        return ProductCsvImporter.ParseCsvText(content);
    }

    private static string ComputeFingerprint(ParsedSession parsed)
    {
        var canonical = string.Join("|",
            parsed.VisitorId,
            parsed.TimestampUtc.ToString("O", CultureInfo.InvariantCulture),
            parsed.CartAdditions.ToString(CultureInfo.InvariantCulture),
            parsed.CartRemovals.ToString(CultureInfo.InvariantCulture),
            parsed.ExitPage,
            string.Join(",", parsed.Pages),
            string.Join(",", parsed.DwellSeconds));
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(canonical));
        return "fp:sha256:" + Convert.ToHexString(bytes).ToLowerInvariant();
    }

    private sealed record ParsedSession(
        string VisitorId,
        DateTime TimestampUtc,
        List<string> Pages,
        List<int> DwellSeconds,
        int CartAdditions,
        int CartRemovals,
        string ExitPage);
}
