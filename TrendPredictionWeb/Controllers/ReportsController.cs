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
using TrendPredictionWeb.Models.FastApi;
using TrendPredictionWeb.Services;

namespace TrendPredictionWeb.Controllers;

[Authorize]
public class ReportsController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly FastApiClient _api;
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public ReportsController(TrendPredictionDbContext db, FastApiClient api)
    {
        _db = db;
        _api = api;
    }

    // الشكل اللي نحمل فيه بيانات التقرير (Predict = الخصائص + SHAP من خدمة رزان، ممكن يكون null)
    private record ReportData(Trend Trend, List<TrendEvidence> Evidence, List<TrendHistory> History, PredictDto? Predict);

    // ================= CSV =================
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportCsv(int trendId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Challenge();

        var data = await LoadDataAsync(trendId, false, ct);
        if (data == null) return NotFound();

        if (data.Evidence.Count == 0 && data.History.Count == 0)
            return Fail(trendId, "Insufficient data available for export.");

        var t = data.Trend;
        var sb = new StringBuilder();

        sb.AppendLine("Trend Report");
        sb.AppendLine($"Trend,{Csv(t.Name)}");
        sb.AppendLine($"Category,{Csv(t.Category?.Name)}");
        sb.AppendLine($"Prediction,{Csv(t.Prediction)}");
        sb.AppendLine($"Trend Score,{Num(t.TrendScore)}");
        sb.AppendLine($"Confidence,{Pct(t.ConfidenceScore)}");
        sb.AppendLine($"Generated (UTC),{DateTime.UtcNow:yyyy-MM-dd HH:mm}");
        sb.AppendLine();

        sb.AppendLine("Evidence");
        sb.AppendLine("Source,Match (0-1),Checked (UTC)");
        foreach (var e in data.Evidence)
            sb.AppendLine($"{Csv(e.DataSource?.SourceName)},{Num(e.EvidenceScore)},{e.CheckedAt:yyyy-MM-dd HH:mm}");
        sb.AppendLine();

        sb.AppendLine("History");
        sb.AppendLine("Recorded (UTC),Trend Score,Confidence,Growth %");
        foreach (var h in data.History)
            sb.AppendLine($"{ToUtc(h.RecordedAt):yyyy-MM-dd HH:mm},{Num(h.TrendScore)},{Num(h.ConfidenceScore)},{Num(h.GrowthRate, "0.0")}");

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

        var data = await LoadDataAsync(trendId, true, ct);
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

    // ================= بناء ملف الـ PDF =================
    private static byte[] BuildPdf(ReportData data)
    {
        var t = data.Trend;
        var p = data.Predict;

        // آخر قيمة نمو من التاريخ
        var lastGrowth = data.History.LastOrDefault(h => h.GrowthRate.HasValue)?.GrowthRate;

        // نقاط الرسوم البيانية (الوقت بتوقيت UTC الصحيح)
        var scorePoints = Points(data.History, h => h.TrendScore, 1);
        var growthPoints = Points(data.History, h => h.GrowthRate, 1);
        var confPoints = Points(data.History, h => h.ConfidenceScore, 100);

        // العوامل المؤثرة مرتبة من الأقوى
        var shap = (p?.Explanation ?? new List<ShapItemDto>())
            .Where(x => x.ShapValue.HasValue)
            .OrderByDescending(x => Math.Abs(x.ShapValue!.Value))
            .ToList();

        // أدلة: آخر قراءة لكل مصدر
        var evidence = data.Evidence
            .GroupBy(e => e.DataSource?.SourceName ?? "-")
            .Select(g => g.First())
            .ToList();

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
                    col.Item().Text($"Generated {DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC")
                        .FontColor(Colors.Grey.Darken1);
                });

                // المحتوى
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(12);

                    // 1) نظرة عامة
                    col.Item().Text(t.Name).FontSize(16).Bold();
                    col.Item().Text($"Category: {t.Category?.Name ?? "-"}");
                    if (!string.IsNullOrWhiteSpace(t.Description))
                        col.Item().Text(t.Description).FontColor(Colors.Grey.Darken2);

                    // 2) أربع أرقام رئيسية
                    col.Item().Row(row =>
                    {
                        row.Spacing(6);
                        row.RelativeItem().Element(c => Stat(c, "Trend Score", Num(t.TrendScore)));
                        row.RelativeItem().Element(c => Stat(c, "Growth", lastGrowth.HasValue ? Num(lastGrowth, "0.0") + "%" : "-"));
                        row.RelativeItem().Element(c => Stat(c, "Confidence", Pct(t.ConfidenceScore)));
                        row.RelativeItem().Element(c => Stat(c, "Prediction (7 days)", t.Prediction ?? "-"));
                    });

                    // 3) فهم التوقع بجملة بسيطة
                    col.Item().Text("Understanding This Prediction").FontSize(13).Bold();
                    col.Item().Text(BuildSummary(t, shap)).LineHeight(1.3f);

                    // 4) الرسوم البيانية
                    col.Item().Text("How It Changed Over Time").FontSize(13).Bold();
                    ChartBlock(col, "Trend Score", "Higher means a stronger trend.", scorePoints, "#6366f1");
                    ChartBlock(col, "Growth (%)", "Above 0 means interest is rising. Below 0 means it is falling.", growthPoints, "#16a34a");
                    ChartBlock(col, "Confidence (%)", "How sure the model is about its prediction.", confPoints, "#f59e0b");

                    // 5) ما اللي أثّر على التوقع
                    col.Item().Text("What Influenced This Prediction").FontSize(13).Bold();
                    if (shap.Count == 0)
                    {
                        col.Item().Text("Detailed explanation is not available right now.")
                            .FontColor(Colors.Grey.Darken1);
                    }
                    else
                    {
                        col.Item().Text(x =>
                        {
                            x.Span("Indigo").FontColor("#6366f1").Bold();
                            x.Span(" = helped the prediction \"" + (t.Prediction ?? "the prediction") + "\".   ");
                            x.Span("Red").FontColor("#ef4444").Bold();
                            x.Span(" = worked against it.");
                        });

                        var max = shap.Max(x => Math.Abs(x.ShapValue!.Value));
                        if (max <= 0) max = 1;

                        foreach (var s in shap)
                        {
                            var v = s.ShapValue!.Value;
                            var d = Describe(s.Feature);
                            var none = Math.Abs(v) < 0.0005;
                            var color = none ? "#9ca3af" : (v > 0 ? "#6366f1" : "#ef4444");
                            var share = none ? 0.02 : Math.Abs(v) / max;
                            var label = none ? "No effect" : (v > 0 ? "Helped " : "Worked against ") + v.ToString("+0.000;-0.000", Inv);

                            col.Item().Row(row =>
                            {
                                row.ConstantItem(105).Text(d.Title).FontSize(9);
                                row.RelativeItem().Element(c => Bar(c, share, color));
                                row.ConstantItem(110).AlignRight().Text(label).FontSize(9).FontColor(color);
                            });
                        }

                        // شرح كل عامل بكلمات بسيطة
                        col.Item().PaddingTop(4).Text("What each factor means").Bold();
                        foreach (var s in shap)
                        {
                            var d = Describe(s.Feature);
                            var valueText = s.Value.HasValue ? $"  (now: {s.Value.Value.ToString("0.###", Inv)})" : "";
                            col.Item().Text(x =>
                            {
                                x.Span(d.Title + ": ").Bold();
                                x.Span(d.Meaning + valueText).FontColor(Colors.Grey.Darken2);
                            });
                        }
                    }

                    // 6) الأدلة
                    col.Item().Text("Evidence").FontSize(13).Bold();
                    if (evidence.Count == 0)
                    {
                        col.Item().Text("No evidence recorded.").FontColor(Colors.Grey.Darken1);
                    }
                    else
                    {
                        col.Item().Text("Match shows how closely the latest news or video fits your keyword. It is not the strength of the trend.")
                            .FontColor(Colors.Grey.Darken1);

                        foreach (var e in evidence)
                        {
                            var isGoogle = (e.DataSource?.SourceName ?? "").Contains("google", StringComparison.OrdinalIgnoreCase);
                            var when = $"Checked {e.CheckedAt:yyyy-MM-dd HH:mm} UTC";

                            if (isGoogle)
                            {
                                // جوجل ترندز يقيس اهتمام البحث، ما له نسبة تطابق
                                col.Item().Row(row =>
                                {
                                    row.ConstantItem(105).Text(e.DataSource?.SourceName ?? "-").FontSize(9);
                                    row.RelativeItem().Text("Search interest tracked").FontSize(9).FontColor(Colors.Grey.Darken1);
                                    row.ConstantItem(150).AlignRight().Text(when).FontSize(8).FontColor(Colors.Grey.Darken1);
                                });
                                continue;
                            }

                            var raw = (double)(e.EvidenceScore ?? 0m);
                            var norm = Math.Clamp(raw > 1 ? raw / 100.0 : raw, 0, 1);

                            col.Item().Row(row =>
                            {
                                row.ConstantItem(105).Text(e.DataSource?.SourceName ?? "-").FontSize(9);
                                row.RelativeItem().Element(c => Bar(c, Math.Max(norm, 0.02), "#6366f1"));
                                row.ConstantItem(150).AlignRight().Text($"{(norm * 100).ToString("0", Inv)}% match - {when}").FontSize(8).FontColor(Colors.Grey.Darken1);
                            });
                        }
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

    // جملة بسيطة تشرح التوقع
    private static string BuildSummary(Trend t, List<ShapItemDto> shap)
    {
        var sb = new StringBuilder();
        sb.Append($"Our model expects \"{t.Name}\" to be {(t.Prediction ?? "unknown").ToLowerInvariant()} over the next 7 days");
        if (t.ConfidenceScore.HasValue)
            sb.Append($", with {(t.ConfidenceScore.Value * 100).ToString("0", Inv)}% confidence");
        sb.Append(". ");

        var toward = shap.Where(x => x.ShapValue > 0.0005).Take(2).Select(x => Describe(x.Feature).Title).ToList();
        var away = shap.Where(x => x.ShapValue < -0.0005).Take(1).Select(x => Describe(x.Feature).Title).ToList();

        if (toward.Count > 0)
            sb.Append("The main reasons: " + string.Join(" and ", toward) + ". ");
        if (away.Count > 0)
            sb.Append("Worked against it: " + string.Join(", ", away) + ".");

        return sb.ToString();
    }

    // اسم + معنى لكل عامل (نفس أسماء صفحة التفاصيل)
    private static (string Title, string Meaning) Describe(string? raw)
    {
        var k = (raw ?? "").ToLowerInvariant();
        if (k.Contains("volume")) return ("Volume", "How popular the keyword is in Google searches right now (0 to 100).");
        if (k.Contains("growth")) return ("Growth", "How much interest changed from the first reading to the latest one.");
        if (k.Contains("veloc")) return ("Velocity", "How fast the search interest is moving up or down.");
        if (k.Contains("engag")) return ("Engagement", "How much people interact (likes, comments) with related videos.");
        if (k.Contains("senti")) return ("Sentiment", "Whether news and videos talk about it in a positive or negative way.");
        if (k.Contains("relev")) return ("Relevance", "How closely the news and videos match the keyword.");
        if (k.Contains("hist")) return ("Historical Behavior", "How steady or jumpy the trend has been in the past.");
        return (raw ?? "-", "A factor the model used.");
    }

    // رسم بياني خطي واحد (أو رسالة لو النقاط قليلة)
    private static void ChartBlock(ColumnDescriptor col, string title, string hint, List<ChartPoint> points, string color)
    {
        col.Item().Text(x =>
        {
            x.Span(title).Bold();
            x.Span("   " + hint).FontSize(9).FontColor(Colors.Grey.Darken1);
        });

        if (points.Count < 2)
        {
            col.Item().Text("Not enough history yet to draw a chart.").FontColor(Colors.Grey.Darken1);
            return;
        }

        var svg = ReportCharts.LineChartSvg(points, color);
        col.Item().Svg(svg);
        col.Item().Text($"From {points.First().Time:yyyy-MM-dd} to {points.Last().Time:yyyy-MM-dd} (UTC). Started at {points.First().Value.ToString("0.##", Inv)}, now {points.Last().Value.ToString("0.##", Inv)}.")
            .FontSize(8).FontColor(Colors.Grey.Darken1);
    }

    // شريط أفقي ملوّن (share بين 0 و 1)
    private static void Bar(IContainer c, double share, string color)
    {
        share = Math.Clamp(share, 0.02, 0.98);
        c.PaddingVertical(3).Row(r =>
        {
            r.RelativeItem((float)share).Height(8).Background(color);
            r.RelativeItem((float)(1 - share)).Height(8).Background(Colors.Grey.Lighten3);
        });
    }

    private static void Stat(IContainer c, string label, string value)
    {
        c.Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(col =>
        {
            col.Item().Text(label).FontSize(9).FontColor(Colors.Grey.Darken1);
            col.Item().Text(value).FontSize(14).Bold();
        });
    }

    // نقاط الرسم من التاريخ (مرتبة من الأقدم للأحدث)
    private static List<ChartPoint> Points(IEnumerable<TrendHistory> history, Func<TrendHistory, decimal?> pick, double scale)
    {
        return history
            .Where(h => pick(h).HasValue)
            .Select(h => new ChartPoint(ToUtc(h.RecordedAt), (double)pick(h)!.Value * scale))
            .OrderBy(p => p.Time)
            .ToList();
    }

    // ======== دوال مشتركة ========

    // التاريخ في TrendHistory محفوظ بتوقيت محلي، نحوله لـ UTC
    private static DateTime ToUtc(DateTime? d) =>
        d.HasValue ? DateTime.SpecifyKind(d.Value, DateTimeKind.Local).ToUniversalTime() : DateTime.MinValue;

    // نجيب بيانات الترند والأدلة والتاريخ (+ الخصائص من خدمة رزان للـ PDF)
    private async Task<ReportData?> LoadDataAsync(int trendId, bool withPredict, CancellationToken ct)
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

        // نرتبها من الأقدم للأحدث عشان الرسم
        history.Reverse();

        PredictDto? predict = null;
        if (withPredict)
        {
            // لو خدمة رزان طافية، التقرير يكمل بدون قسم الشرح
            predict = await _api.GetPredictionAsync(Convert.ToInt32(trend.CategoryId), trend.Name, ct);
        }

        return new ReportData(trend, evidence, history, predict);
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
        $"trend-report-{trendId}-{DateTime.UtcNow:yyyyMMdd-HHmm}.{ext}";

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