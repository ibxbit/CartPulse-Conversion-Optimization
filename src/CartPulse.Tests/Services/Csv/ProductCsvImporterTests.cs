using CartPulse.Api.Services.Csv;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Services.Csv;

public class ProductCsvImporterTests
{
    [Fact]
    public void ParseCsvText_HandlesQuotedAndEscapedCommas()
    {
        var rows = ProductCsvImporter.ParseCsvText(
            "a,b,c\n\"hello, world\",\"with \"\"quote\"\"\",plain\n");
        Assert.Equal(2, rows.Count);
        Assert.Equal("hello, world", rows[1][0]);
        Assert.Equal("with \"quote\"", rows[1][1]);
        Assert.Equal("plain", rows[1][2]);
    }

    [Fact]
    public async Task ImportAsync_PartialSuccess()
    {
        using var f = new DbFactory();
        await using var ctx = f.CreateContext();
        var importer = new ProductCsvImporter(ctx);

        var csv =
            "Sku,Name,Category,PriceUsd,StockQuantity,MarginPercent\n" +
            "OK-1,Widget,Gadgets,1.0,5,10\n" +
            ",MissingSku,Gadgets,1.0,1,5\n";

        using var ms = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(csv));
        var result = await importer.ImportAsync(ms, default);
        Assert.Equal(1, result.Inserted);
        Assert.Equal(1, result.Skipped);
        Assert.Single(result.Errors);
        Assert.Equal("Sku", result.Errors[0].Field);
    }
}
