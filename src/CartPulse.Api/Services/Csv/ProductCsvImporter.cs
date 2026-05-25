using System.Globalization;
using System.Text;
using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Shared.Dtos.Products;
using Microsoft.EntityFrameworkCore;

namespace CartPulse.Api.Services.Csv;

public interface IProductCsvImporter
{
    public const int MaxRows = 1000;

    Task<ImportResult> ImportAsync(Stream csvStream, CancellationToken ct);
}

public sealed class ProductCsvImporter : IProductCsvImporter
{
    private static readonly string[] RequiredHeaders =
    {
        "Sku", "Name", "Category", "PriceUsd", "StockQuantity", "MarginPercent"
    };

    private readonly AppDbContext _db;

    public ProductCsvImporter(AppDbContext db)
    {
        _db = db;
    }

    public async Task<ImportResult> ImportAsync(Stream csvStream, CancellationToken ct)
    {
        var result = new ImportResult();

        var records = ParseCsv(csvStream);
        if (records.Count == 0)
        {
            result.Errors.Add(new ImportError { Row = 0, Field = "file", Message = "CSV file is empty." });
            return result;
        }

        var header = records[0];
        var headerIndex = MapHeader(header);
        var missingHeaders = RequiredHeaders.Where(h => !headerIndex.ContainsKey(h)).ToList();
        if (missingHeaders.Count > 0)
        {
            result.Errors.Add(new ImportError
            {
                Row = 1,
                Field = string.Join(",", missingHeaders),
                Message = "Missing required header columns."
            });
            return result;
        }

        var dataRows = records.Skip(1).ToList();
        result.TotalRows = dataRows.Count;

        if (dataRows.Count > IProductCsvImporter.MaxRows)
        {
            result.Errors.Add(new ImportError
            {
                Row = 0,
                Field = "file",
                Message = $"Row count {dataRows.Count} exceeds maximum allowed {IProductCsvImporter.MaxRows}."
            });
            return result;
        }

        var pending = new Dictionary<string, ParsedRow>(StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < dataRows.Count; i++)
        {
            var rowNum = i + 2; // header is row 1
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

            if (pending.ContainsKey(parsed!.Sku))
            {
                result.Errors.Add(new ImportError
                {
                    Row = rowNum,
                    Field = nameof(Product.Sku),
                    Message = $"Duplicate SKU '{parsed.Sku}' within file; first occurrence kept."
                });
                result.Skipped++;
                continue;
            }

            pending[parsed.Sku] = parsed;
        }

        if (pending.Count == 0)
        {
            return result;
        }

        var skus = pending.Keys.ToList();
        var existing = await _db.Products
            .Where(p => skus.Contains(p.Sku))
            .ToListAsync(ct);
        var existingMap = existing.ToDictionary(p => p.Sku, StringComparer.OrdinalIgnoreCase);

        var nowUtc = DateTime.UtcNow;
        foreach (var (sku, parsed) in pending)
        {
            if (existingMap.TryGetValue(sku, out var product))
            {
                product.Name = parsed.Name;
                product.Category = parsed.Category;
                product.PriceUsd = parsed.PriceUsd;
                product.StockQuantity = parsed.StockQuantity;
                product.MarginPercent = parsed.MarginPercent;
                product.UpdatedAtUtc = nowUtc;
                result.Updated++;
            }
            else
            {
                _db.Products.Add(new Product
                {
                    Sku = parsed.Sku,
                    Name = parsed.Name,
                    Category = parsed.Category,
                    PriceUsd = parsed.PriceUsd,
                    StockQuantity = parsed.StockQuantity,
                    MarginPercent = parsed.MarginPercent,
                    AbandonmentRate = 0m,
                    CreatedAtUtc = nowUtc,
                    UpdatedAtUtc = nowUtc
                });
                result.Inserted++;
            }
        }

        await _db.SaveChangesAsync(ct);
        return result;
    }

    private static (ParsedRow? parsed, List<ImportError> errors) ValidateRow(
        int rowNum,
        List<string> row,
        IReadOnlyDictionary<string, int> headerIndex)
    {
        var errors = new List<ImportError>();

        var sku = GetField(row, headerIndex, "Sku");
        var name = GetField(row, headerIndex, "Name");
        var category = GetField(row, headerIndex, "Category");
        var priceRaw = GetField(row, headerIndex, "PriceUsd");
        var stockRaw = GetField(row, headerIndex, "StockQuantity");
        var marginRaw = GetField(row, headerIndex, "MarginPercent");

        if (string.IsNullOrWhiteSpace(sku)) errors.Add(Err(rowNum, "Sku", "Sku is required."));
        else if (sku.Length > 64) errors.Add(Err(rowNum, "Sku", "Sku exceeds 64 characters."));

        if (string.IsNullOrWhiteSpace(name)) errors.Add(Err(rowNum, "Name", "Name is required."));
        else if (name.Length > 256) errors.Add(Err(rowNum, "Name", "Name exceeds 256 characters."));

        if (string.IsNullOrWhiteSpace(category)) errors.Add(Err(rowNum, "Category", "Category is required."));
        else if (category.Length > 128) errors.Add(Err(rowNum, "Category", "Category exceeds 128 characters."));

        if (!TryParseDecimal(priceRaw, out var price) || price < 0)
        {
            errors.Add(Err(rowNum, "PriceUsd", "PriceUsd must be a non-negative decimal."));
        }
        if (!TryParseInt(stockRaw, out var stock) || stock < 0)
        {
            errors.Add(Err(rowNum, "StockQuantity", "StockQuantity must be a non-negative integer."));
        }
        if (!TryParseDecimal(marginRaw, out var margin) || margin < 0 || margin > 100)
        {
            errors.Add(Err(rowNum, "MarginPercent", "MarginPercent must be a decimal between 0 and 100."));
        }

        if (errors.Count > 0)
        {
            return (null, errors);
        }

        return (new ParsedRow(
            sku!.Trim(),
            name!.Trim(),
            category!.Trim(),
            price,
            stock,
            margin), errors);
    }

    private static ImportError Err(int row, string field, string message) =>
        new() { Row = row, Field = field, Message = message };

    private static string? GetField(List<string> row, IReadOnlyDictionary<string, int> headerIndex, string column)
    {
        if (!headerIndex.TryGetValue(column, out var idx)) return null;
        if (idx >= row.Count) return null;
        return row[idx];
    }

    private static bool TryParseDecimal(string? raw, out decimal value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        return decimal.TryParse(raw.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryParseInt(string? raw, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        return int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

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

    private static List<List<string>> ParseCsv(Stream stream)
    {
        using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
        var content = reader.ReadToEnd();
        return ParseCsvText(content);
    }

    internal static List<List<string>> ParseCsvText(string text)
    {
        var records = new List<List<string>>();
        var current = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;

        void EndField()
        {
            current.Add(field.ToString());
            field.Clear();
        }

        void EndRecord()
        {
            if (current.Count > 0 && !(current.Count == 1 && string.IsNullOrEmpty(current[0])))
            {
                records.Add(current);
            }
            current = new List<string>();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];

            if (inQuotes)
            {
                if (c == '"')
                {
                    if (i + 1 < text.Length && text[i + 1] == '"')
                    {
                        field.Append('"');
                        i++;
                    }
                    else
                    {
                        inQuotes = false;
                    }
                    continue;
                }
                field.Append(c);
                continue;
            }

            switch (c)
            {
                case '"':
                    inQuotes = true;
                    break;
                case ',':
                    EndField();
                    break;
                case '\r':
                    break;
                case '\n':
                    EndField();
                    EndRecord();
                    break;
                default:
                    field.Append(c);
                    break;
            }
        }

        if (field.Length > 0 || current.Count > 0)
        {
            EndField();
            EndRecord();
        }

        return records;
    }

    private sealed record ParsedRow(
        string Sku,
        string Name,
        string Category,
        decimal PriceUsd,
        int StockQuantity,
        decimal MarginPercent);
}
