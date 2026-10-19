using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Controllers;

[Authorize]
public class ReportsController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // الجملة التوضيحية المطلوبة (توضح أن Prediction توقع وليس مبيعات فعلية)
    private const string Disclaimer =
        "Note: Prediction is the model's forecast for the next 7 days, not actual sales results.";

    public ReportsController(TrendPredictionDbContext db)
    {
        _db = db;
    }

    // الشكل اللي نحمل فيه بيانات التقرير
    private record ReportData(Trend Trend, List<TrendEvidence> Evidence, List<TrendHistory> History);

    // ================= CSV =================
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportCsv(int trendId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Challenge();

        var data = await LoadDataAsync(trendId, ct);
        if (data == null) return NotFound();

        if (data.Evidence.Count == 0 && data.History.Count == 0)
            return Fail(trendId, "Insufficient data available for export.");

        var t = data.Trend;
        var sb = new StringBuilder();

        // يخلي Excel يعرف أن الفاصل هو الفاصلة (حتى لو إعدادات الجهاز مختلفة)
        sb.AppendLine("sep=,");

        sb.AppendLine("Trend Report");
        sb.AppendLine($"Trend,{Csv(t.Name)}");
        sb.AppendLine($"Category,{Csv(t.Category?.Name)}");
        sb.AppendLine($"Prediction,{Csv(t.Prediction)}");
        sb.AppendLine($"Trend Score,{Num(t.TrendScore)}");
        sb.AppendLine($"Confidence,{Pct(t.ConfidenceScore)}");
        sb.AppendLine($"Data last updated (UTC),{DataDate(data)}");
        sb.AppendLine($"Generated (UTC),{DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", Inv)}");
        sb.AppendLine(Csv(Disclaimer));
        sb.AppendLine();

        sb.AppendLine("Evidence");
        sb.AppendLine("Source,Evidence Score,Checked (UTC)");
        foreach (var e in data.Evidence)
            sb.AppendLine($"{Csv(e.DataSource?.SourceName)},{Num(e.EvidenceScore)},{e.CheckedAt.ToString("yyyy-MM-dd HH:mm", Inv)}");
        sb.AppendLine();

        sb.AppendLine("History");
        sb.AppendLine("Recorded (UTC),Trend Score,Confidence,Growth %");
        foreach (var h in data.History)
            sb.AppendLine($"{h.RecordedAt.ToString("yyyy-MM-dd HH:mm", Inv)},{Num(h.TrendScore)},{Num(h.ConfidenceScore)},{Num(h.GrowthRate, "0.0")}");

        if (!await SaveReportAsync(userId, trendId, "CSV", ct))
            return Fail(trendId, "Report export failed. Please try again later.");

        // UTF-8 مع BOM عشان Excel يقرأه صح
        var bytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString()))
            .ToArray();

        return File(bytes, "text/csv", FileName(trendId, "csv"));
    }

    // ================= PDF =================
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportPdf(int trendId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Challenge();

        var data = await LoadDataAsync(trendId, ct);
        if (data == null) return NotFound();

        if (data.Evidence.Count == 0 && data.History.Count == 0)
            return Fail(trendId, "Insufficient data available for export.");

        byte[] pdf;
        try
        {
            pdf = BuildPdf(data);
        }
        catch (Exception)
        {
            return Fail(trendId, "Report export failed. Please try again later.");
        }

        if (!await SaveReportAsync(userId, trendId, "PDF", ct))
            return Fail(trendId, "Report export failed. Please try again later.");

        return File(pdf, "application/pdf", FileName(trendId, "pdf"));
    }

    // نبني ملف الـ PDF
    private static byte[] BuildPdf(ReportData data)
    {
        var t = data.Trend;

        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(10));

                // الرأس
                page.Header().Column(col =>
                {
                    col.Item().Text("Trend Report").FontSize(20).Bold();
                    col.Item().Text($"Generated {DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", Inv)} UTC")
                        .FontColor(Colors.Grey.Darken1);
                    col.Item().Text($"Data last updated: {DataDate(data)}")
                        .FontColor(Colors.Grey.Darken1);
                });

                // المحتوى
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);

                    // معلومات الترند
                    col.Item().Text(t.Name).FontSize(16).Bold();
                    col.Item().Text($"Category: {t.Category?.Name ?? "-"}");
                    if (!string.IsNullOrWhiteSpace(t.Description))
                        col.Item().Text(t.Description).FontColor(Colors.Grey.Darken2);

                    // الأرقام الرئيسية
                    col.Item().Row(row =>
                    {
                        row.RelativeItem().Element(c => Stat(c, "Trend Score", Num(t.TrendScore)));
                        row.RelativeItem().Element(c => Stat(c, "Confidence", Pct(t.ConfidenceScore)));
                        row.RelativeItem().Element(c => Stat(c, "Prediction (7 days)", t.Prediction ?? "-"));
                    });

                    // الجملة التوضيحية
                    col.Item().Text(Disclaimer).Italic().FontSize(9).FontColor(Colors.Grey.Darken2);

                    // الأدلة
                    col.Item().Text("Evidence").FontSize(13).Bold();
                    if (data.Evidence.Count == 0)
                    {
                        col.Item().Text("No evidence recorded.").FontColor(Colors.Grey.Darken1);
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(3);
                                c.RelativeColumn(1);
                                c.RelativeColumn(2);
                            });

                            table.Header(h =>
                            {
                                h.Cell().Element(HeaderCell).Text("Source");
                                h.Cell().Element(HeaderCell).Text("Score");
                                h.Cell().Element(HeaderCell).Text("Checked (UTC)");
                            });

                            foreach (var e in data.Evidence)
                            {
                                table.Cell().Element(BodyCell).Text(e.DataSource?.SourceName ?? "-");
                                table.Cell().Element(BodyCell).Text(Num(e.EvidenceScore));
                                table.Cell().Element(BodyCell).Text(e.CheckedAt.ToString("yyyy-MM-dd HH:mm", Inv));
                            }
                        });
                    }

                    // التاريخ
                    col.Item().Text("History").FontSize(13).Bold();
                    if (data.History.Count == 0)
                    {
                        col.Item().Text("No history recorded.").FontColor(Colors.Grey.Darken1);
                    }
                    else
                    {
                        col.Item().Table(table =>
                        {
                            table.ColumnsDefinition(c =>
                            {
                                c.RelativeColumn(2);
                                c.RelativeColumn(1);
                                c.RelativeColumn(1);
                                c.RelativeColumn(1);
                            });

                            table.Header(h =>
                            {
                                h.Cell().Element(HeaderCell).Text("Recorded (UTC)");
                                h.Cell().Element(HeaderCell).Text("Trend Score");
                                h.Cell().Element(HeaderCell).Text("Confidence");
                                h.Cell().Element(HeaderCell).Text("Growth %");
                            });

                            foreach (var h in data.History)
                            {
                                table.Cell().Element(BodyCell).Text(h.RecordedAt.ToString("yyyy-MM-dd HH:mm", Inv));
                                table.Cell().Element(BodyCell).Text(Num(h.TrendScore));
                                table.Cell().Element(BodyCell).Text(Num(h.ConfidenceScore));
                                table.Cell().Element(BodyCell).Text(Num(h.GrowthRate, "0.0"));
                            }
                        });
                    }
                });

                // التذييل
                page.Footer().AlignCenter().Text(x =>
                {
                    x.Span("Page ");
                    x.CurrentPageNumber();
                    x.Span(" of ");
                    x.TotalPages();
                });
            });
        }).GeneratePdf();
    }

    // ======== دوال مساعدة للشكل ========
    private static void Stat(IContainer c, string label, string value)
    {
        c.Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(col =>
        {
            col.Item().Text(label).FontSize(9).FontColor(Colors.Grey.Darken1);
            col.Item().Text(value).FontSize(14).Bold();
        });
    }

    private static IContainer HeaderCell(IContainer c) =>
        c.Background(Colors.Grey.Lighten3).Padding(4).DefaultTextStyle(x => x.SemiBold());

    private static IContainer BodyCell(IContainer c) =>
        c.BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4);

    // ======== دوال مشتركة ========

    // نجيب بيانات الترند والأدلة والتاريخ من القاعدة
    private async Task<ReportData?> LoadDataAsync(int trendId, CancellationToken ct)
    {
        var trend = await _db.Trends
            .AsNoTracking()
            .Include(t => t.Category)
            .FirstOrDefaultAsync(t => t.TrendId == trendId, ct);

        if (trend == null) return null;

        var evidence = await _db.TrendEvidences
            .AsNoTracking()
            .Include(e => e.DataSource)
            .Where(e => e.TrendId == trendId)
            .OrderByDescending(e => e.CheckedAt)
            .ToListAsync(ct);

        var history = await _db.TrendHistories
            .AsNoTracking()
            .Where(h => h.TrendId == trendId)
            .OrderByDescending(h => h.RecordedAt)
            .Take(30)
            .ToListAsync(ct);

        return new ReportData(trend, evidence, history);
    }

    // آخر تاريخ تحديث للبيانات (أحدث تاريخ بين التاريخ والأدلة)
    private static string DataDate(ReportData d)
    {
        var dates = d.History.Select(h => (DateTime?)h.RecordedAt)
            .Concat(d.Evidence.Select(e => (DateTime?)e.CheckedAt))
            .Where(x => x.HasValue)
            .Select(x => x!.Value)
            .ToList();

        return dates.Count == 0
            ? "-"
            : dates.Max().ToString("yyyy-MM-dd HH:mm", Inv) + " UTC";
    }

    // نسجّل التقرير في جدول Reports
    private async Task<bool> SaveReportAsync(int userId, int trendId, string format, CancellationToken ct)
    {
        try
        {
            _db.Reports.Add(new Report
            {
                UserId = userId,
                TrendId = trendId,
                GeneratedAt = DateTime.UtcNow,
                Format = format
            });
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    // رسالة خطأ ونرجع لصفحة التفاصيل
    private IActionResult Fail(int trendId, string message)
    {
        TempData["Error"] = message;
        return RedirectToAction("Details", "Trends", new { id = trendId });
    }

    private static string FileName(int trendId, string ext) =>
        $"trend-report-{trendId}-{DateTime.UtcNow.ToString("yyyyMMdd-HHmm", Inv)}.{ext}";

    private static string Num(decimal? v, string fmt = "0.00") =>
        v.HasValue ? v.Value.ToString(fmt, Inv) : "-";

    private static string Pct(decimal? v) =>
        v.HasValue ? (v.Value * 100).ToString("0.0", Inv) + "%" : "-";

    // نجهّز النص ليكون آمن داخل CSV
    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}