using CartPulse.Api.Util;
using CartPulse.Shared.Dtos.Reports;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CartPulse.Api.Services.Reporting;

public sealed class PdfBuildContext
{
    public Guid ReportId { get; init; }
    public ReportExportRequest Filter { get; init; } = new();
    public DateTime FromUtc { get; init; }
    public DateTime ToUtc { get; init; }
    public DateTime GeneratedAtUtc { get; init; }
    public int ChartsAvailable { get; init; }
    public string? Warning { get; init; }
}

public interface IPdfDocumentBuilder
{
    byte[] Build(PdfBuildContext context, IReadOnlyList<ReportChart> charts);
}

public sealed class PdfDocumentBuilder : IPdfDocumentBuilder
{
    // The middle table column at RelativeColumn(7) of 10 within an A4 page
    // (170mm content area) is ~119mm wide; subtract the cell's Padding(2) on
    // each side and you have ~115mm usable. Anything larger than that throws
    // QuestPDF's "conflicting size constraints" layout error, so cap at 100mm
    // for safe headroom on every chart variant.
    private const float MaxBarLengthMm = 100f;

    private readonly ITimeFormatter _time;

    public PdfDocumentBuilder(ITimeFormatter time)
    {
        _time = time;
    }

    public byte[] Build(PdfBuildContext context, IReadOnlyList<ReportChart> charts)
    {
        var doc = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(20, Unit.Millimetre);
                page.PageColor(Colors.White);
                page.DefaultTextStyle(t => t.FontSize(10).FontColor(Colors.Grey.Darken4));

                page.Header().Element(c => RenderHeader(c, context));
                page.Content().Element(c => RenderContent(c, context, charts));
                page.Footer().AlignCenter().Text(t =>
                {
                    t.Span("CartPulse Report ").SemiBold();
                    t.Span(context.ReportId.ToString());
                    t.Span("  •  Page ");
                    t.CurrentPageNumber();
                    t.Span(" of ");
                    t.TotalPages();
                });
            });
        });
        return doc.GeneratePdf();
    }

    private void RenderHeader(IContainer container, PdfBuildContext context)
    {
        container.Column(col =>
        {
            col.Item().Text("CartPulse Conversion Optimization Report")
                .FontSize(18).Bold().FontColor(Colors.Blue.Darken3);

            col.Item().PaddingTop(4).Text(t =>
            {
                t.Span("Generated: ").SemiBold();
                t.Span(_time.FormatDateAnd12Hour(context.GeneratedAtUtc));
                t.Span("  ");
                t.Span($"({_time.TimezoneId})").FontColor(Colors.Grey.Darken2);
            });

            col.Item().Text(t =>
            {
                t.Span("Window: ").SemiBold();
                t.Span($"{context.FromUtc:yyyy-MM-dd HH:mm} → {context.ToUtc:yyyy-MM-dd HH:mm} UTC");
            });

            if (!string.IsNullOrWhiteSpace(context.Filter.ProductCategory))
            {
                col.Item().Text(t =>
                {
                    t.Span("Product Category: ").SemiBold();
                    t.Span(context.Filter.ProductCategory!);
                });
            }
            if (context.Filter.AbandonmentType.HasValue)
            {
                col.Item().Text(t =>
                {
                    t.Span("Abandonment Type: ").SemiBold();
                    t.Span(context.Filter.AbandonmentType.Value.ToString());
                });
            }

            if (!string.IsNullOrWhiteSpace(context.Warning))
            {
                col.Item().PaddingTop(6).Background(Colors.Orange.Lighten4).Padding(6).Text(t =>
                {
                    t.Span("Warning: ").Bold().FontColor(Colors.Orange.Darken3);
                    t.Span(context.Warning!).FontColor(Colors.Orange.Darken4);
                });
            }
        });
    }

    private void RenderContent(IContainer container, PdfBuildContext context, IReadOnlyList<ReportChart> charts)
    {
        container.PaddingVertical(10).Column(col =>
        {
            col.Spacing(12);

            col.Item().Text(t =>
            {
                t.Span("Charts rendered: ").SemiBold();
                t.Span($"{charts.Count} of {context.ChartsAvailable} available");
            });

            for (var i = 0; i < charts.Count; i++)
            {
                var chart = charts[i];
                col.Item().Element(c => RenderChart(c, i + 1, chart));
            }
        });
    }

    private void RenderChart(IContainer container, int index, ReportChart chart)
    {
        container.Border(0.5f).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(col =>
        {
            col.Item().Text(t =>
            {
                t.Span($"{index}. ").SemiBold().FontColor(Colors.Grey.Darken2);
                t.Span(chart.Title).Bold().FontColor(Colors.Blue.Darken2);
            });

            if (!string.IsNullOrWhiteSpace(chart.Subtitle))
            {
                col.Item().Text(chart.Subtitle).FontSize(9).FontColor(Colors.Grey.Darken2);
            }

            col.Item().PaddingTop(6);

            if (chart.Points.Count == 0)
            {
                col.Item().Text("No data in selected window.").Italic().FontColor(Colors.Grey.Darken1);
                return;
            }

            var maxValue = chart.Points.Max(p => Math.Abs(p.Value));
            if (maxValue == 0) maxValue = 1m;

            col.Item().Table(table =>
            {
                table.ColumnsDefinition(c =>
                {
                    c.RelativeColumn(2);
                    c.RelativeColumn(7);
                    c.RelativeColumn(1);
                });

                foreach (var point in chart.Points)
                {
                    var widthPct = (float)(Math.Abs(point.Value) / maxValue);
                    if (widthPct > 1f) widthPct = 1f;
                    // QuestPDF rejects a container with Width(0)+Height(>0) as a
                    // "conflicting size constraints" layout error. Floor the bar
                    // at a hairline width so a zero-value point still renders.
                    var widthMm = Math.Max(0.5f, widthPct * MaxBarLengthMm);

                    table.Cell().Padding(2).Text(point.Label).FontSize(9);
                    table.Cell().Padding(2).Element(c =>
                    {
                        c.Background(Colors.Grey.Lighten4).Padding(0).Element(inner =>
                        {
                            inner.Width(widthMm, Unit.Millimetre)
                                 .Height(8, Unit.Millimetre)
                                 .Background(Colors.Blue.Medium);
                        });
                    });
                    table.Cell().Padding(2).AlignRight().Text(FormatValue(point.Value)).FontSize(9);
                }
            });
        });
    }

    private static string FormatValue(decimal value)
    {
        if (value == Math.Truncate(value)) return ((long)value).ToString();
        return value.ToString("0.##");
    }
}
