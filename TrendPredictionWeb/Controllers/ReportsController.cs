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

        // أول سطر يخلي Excel يفصل الأعمدة بالفاصلة
        sb.AppendLine("sep=,");
        sb.AppendLine("Trend Report");
        sb.AppendLine($"Trend,{Csv(t.Name)}");
        sb.AppendLine($"Category,{Csv(t.Category?.Name)}");
        sb.AppendLine($"Prediction,{Csv(t.Prediction)}");
        sb.AppendLine($"Trend Score,{Num(t.TrendScore)}");
        sb.AppendLine($"Confidence,{Pct(t.ConfidenceScore)}");
        sb.AppendLine($"Generated,{Local(DateTime.UtcNow)}");
        sb.AppendLine($"Data last updated,{DataUpdated(data)}");
        sb.AppendLine($"Note,{Csv(ForecastNote)}");
        sb.AppendLine();

        sb.AppendLine("Evidence");
        sb.AppendLine("Source,Match (0-1),Checked");
        foreach (var e in data.Evidence)
        {
            // جوجل ترندز ما له نسبة تطابق، نخلي الخانة فاضية
            var isGoogle = (e.DataSource?.SourceName ?? "").Contains("google", StringComparison.OrdinalIgnoreCase);
            var match = isGoogle ? "" : Num(e.EvidenceScore);
            sb.AppendLine($"{Csv(e.DataSource?.SourceName)},{match},{Local(e.CheckedAt)}");
        }
        sb.AppendLine();

        sb.AppendLine("History");
        sb.AppendLine("Recorded,Trend Score,Confidence,Growth %");
        foreach (var h in data.History)
            sb.AppendLine($"{Local(ToUtc(h.RecordedAt))},{Num(h.TrendScore)},{Num(h.ConfidenceScore)},{Num(h.GrowthRate, "0.0")}");

        if (!await SaveReportWithRetryAsync(userId, trendId, "CSV", ct))
            return Fail(trendId, "Report export failed. Please try again later.");

        // UTF-8 مع BOM عشان Excel يقرأه صح
        var bytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString()))
            .ToArray();

        return File(bytes, "text/csv", FileName(data.Trend.Name, "csv"));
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

        // 5.8 تصدير PDF: لو فشل نعيد المحاولة (حتى 3 مرات) قبل ما نعرض رسالة الخطأ (5.10)
        byte[]? pdf = null;
        for (var attempt = 1; attempt <= MaxExportAttempts && pdf == null; attempt++)
        {
            try
            {
                pdf = BuildPdf(data);
            }
            catch (Exception)
            {
                if (attempt < MaxExportAttempts)
                    await Task.Delay(300, ct);
            }
        }

        if (pdf == null)
            return Fail(trendId, "Report export failed. Please try again later.");

        if (!await SaveReportWithRetryAsync(userId, trendId, "PDF", ct))
            return Fail(trendId, "Report export failed. Please try again later.");

        return File(pdf, "application/pdf", FileName(data.Trend.Name, "pdf"));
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

                // المحتوى
                // العنوان والتاريخ داخل المحتوى (مو page.Header) عشان يطلعون بالصفحة الأولى فقط
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(8);

                    col.Item().Column(head =>
                    {
                        head.Item().Text("Trend Report").FontSize(20).Bold();
                        head.Item().Text($"Generated {Local(DateTime.UtcNow)}")
                            .FontColor(Colors.Grey.Darken1);
                    });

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

                    // تاريخ آخر تحديث للبيانات + توضيح إن التوقع مو مبيعات فعلية
                    col.Item().Text($"Data last updated: {DataUpdated(data)}")
                        .FontSize(9).FontColor(Colors.Grey.Darken1);
                    col.Item().Text("Note: " + ForecastNote)
                        .FontSize(9).FontColor(Colors.Grey.Darken1);

                    // 3) فهم التوقع بجملة بسيطة
                    // EnsureSpace: لو ما بقي مكان كافي تحت العنوان، العنوان ينتقل للصفحة الجاية (ما يبقى لحاله)
                    col.Item().EnsureSpace(90).Text("Understanding This Prediction").FontSize(13).Bold();
                    col.Item().Text(BuildSummary(t, shap)).LineHeight(1.3f);

                    // كل قسم يبقى كتلة وحدة (ShowEntire): لو ما وسع في الصفحة ينتقل كله للصفحة الجاية
                    // 4) الرسوم البيانية (العنوان والرسمات الثلاث مع بعض)
                    col.Item().ShowEntire().Column(sec =>
                    {
                        sec.Spacing(8);
                        sec.Item().Text("How It Changed Over Time").FontSize(13).Bold();
                        ChartBlock(sec, "Trend Score", scorePoints, "#6366f1", "Overall strength of the trend (0 to 1). Higher means a stronger trend.");
                        ChartBlock(sec, "Growth (%)", growthPoints, "#16a34a", "How much interest changed over the period. Negative means interest is falling.");
                        ChartBlock(sec, "Confidence (%)", confPoints, "#f59e0b", "How sure the model is about its prediction.");
                    });

                    // 5) ما اللي أثّر على التوقع (العنوان والأشرطة والشرح مع بعض)
                    col.Item().ShowEntire().Column(sec =>
                    {
                        sec.Spacing(8);
                        sec.Item().Text("What Influenced This Prediction").FontSize(13).Bold();
                        if (shap.Count == 0)
                        {
                            sec.Item().Text("Detailed explanation is not available right now.")
                                .FontColor(Colors.Grey.Darken1);
                            return;
                        }

                        // نفس مفتاح الألوان اللي بصفحة التفاصيل (مربعات ملوّنة مرسومة، لأن خط PDF ما فيه الحرف ■)
                        sec.Item().Row(legend =>
                        {
                            legend.ConstantItem(8).AlignMiddle().Height(8).Background("#6366f1");
                            legend.AutoItem().PaddingLeft(4).PaddingRight(16)
                                .Text("Helped the prediction (" + (t.Prediction ?? "-") + ")");
                            legend.ConstantItem(8).AlignMiddle().Height(8).Background("#ef4444");
                            legend.AutoItem().PaddingLeft(4).Text("Worked against it");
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
                            var label = none ? "No effect" : "Effect: " + (v > 0 ? "Helped " : "Worked against ") + v.ToString("+0.000;-0.000", Inv);

                            // الاسم + القيمة الحالية (مثل صفحة التفاصيل)
                            sec.Item().Row(row =>
                            {
                                row.RelativeItem().Text(x =>
                                {
                                    x.Span(d.Title).Bold().FontSize(9);
                                    x.Span("  ·  Value now: " + ValueNow(s)).FontSize(9).FontColor(Colors.Grey.Darken1);
                                });
                                row.ConstantItem(150).AlignRight().Text(label).FontSize(8.5f).FontColor(color);
                            });
                            sec.Item().Element(c => Bar(c, share, color));
                        }

                        // سطر يوضح "No effect" والفرق بين القيمة والأثر (نفس كلام الصفحة)
                        sec.Item().Text("No effect = the model did not use this factor for this prediction. The value (now) is the real measurement; the effect is how much the model used it, so a low or negative value can still push the prediction up.")
                            .FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                    });

                    // شرح كل عامل بكلمات بسيطة (كتلة وحدة)
                    if (shap.Count > 0)
                    {
                        col.Item().ShowEntire().Column(sec =>
                        {
                            sec.Spacing(4);
                            sec.Item().Text("What each factor means").Bold();
                            foreach (var s in shap)
                            {
                                var d = Describe(s.Feature);
                                sec.Item().Text(x =>
                                {
                                    x.Span(d.Title + ": ").Bold();
                                    x.Span(d.Meaning).FontColor(Colors.Grey.Darken2);
                                });
                            }
                        });
                    }

                    // 6) الأدلة على شكل أشرطة (العنوان والأشرطة مع بعض)
                    col.Item().ShowEntire().Column(sec =>
                    {
                        sec.Spacing(6);
                        sec.Item().Text("Evidence").FontSize(13).Bold();
                        if (evidence.Count == 0)
                        {
                            sec.Item().Text("No evidence recorded.").FontColor(Colors.Grey.Darken1);
                            return;
                        }

                        sec.Item().Text("Match shows how closely the latest news or video fits your keyword. It is not the strength of the trend.")
                            .FontColor(Colors.Grey.Darken1);

                        foreach (var e in evidence)
                        {
                            var isGoogle = (e.DataSource?.SourceName ?? "").Contains("google", StringComparison.OrdinalIgnoreCase);
                            var when = $"Checked {Local(e.CheckedAt)}";

                            if (isGoogle)
                            {
                                // جوجل ترندز يقيس اهتمام البحث، ما له نسبة تطابق
                                sec.Item().Row(row =>
                                {
                                    row.ConstantItem(105).Text(e.DataSource?.SourceName ?? "-").FontSize(9);
                                    row.RelativeItem().Text("Search interest tracked").FontSize(9).FontColor(Colors.Grey.Darken1);
                                    row.ConstantItem(150).AlignRight().Text(when).FontSize(8).FontColor(Colors.Grey.Darken1);
                                });
                                continue;
                            }

                            var raw = (double)(e.EvidenceScore ?? 0m);
                            var norm = Math.Clamp(raw > 1 ? raw / 100.0 : raw, 0, 1);

                            sec.Item().Row(row =>
                            {
                                row.ConstantItem(105).Text(e.DataSource?.SourceName ?? "-").FontSize(9);
                                row.RelativeItem().Element(c => Bar(c, Math.Max(norm, 0.02), "#6366f1"));
                                row.ConstantItem(150).AlignRight().Text($"{(norm * 100).ToString("0", Inv)}% match - {when}").FontSize(8).FontColor(Colors.Grey.Darken1);
                            });
                        }
                    });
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

    // اسم بسيط + معنى لكل عامل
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

    // القيمة الحالية بنفس شكل صفحة التفاصيل (النمو بنسبة، والباقي أرقام قصيرة)
    private static string ValueNow(ShapItemDto s)
    {
        if (!s.Value.HasValue) return "-";
        var v = s.Value.Value;
        var k = (s.Feature ?? "").ToLowerInvariant();
        if (k.Contains("growth")) return v.ToString("0.0", Inv) + "%";
        return Math.Abs(v) >= 1 ? v.ToString("0.##", Inv) : v.ToString("0.###", Inv);
    }

    // رسم بياني خطي واحد (أو رسالة لو النقاط قليلة)
    private static void ChartBlock(ColumnDescriptor col, string title, List<ChartPoint> points, string color, string note)
    {
        // ShowEntire: اسم الرسمة والرسمة والتاريخ يبقون مع بعض بنفس الصفحة (لو ما وسعت ينتقلون كلهم للصفحة اللي بعدها)
        col.Item().ShowEntire().Column(c =>
        {
            c.Item().Text(title).Bold();
            if (points.Count < 2)
            {
                c.Item().Text("Not enough history yet to draw a chart.").FontColor(Colors.Grey.Darken1);
                return;
            }

            // ارتفاع أصغر (105) عشان الرسمات الثلاث تتسع تحت بعض في الصفحة
            var svg = ReportCharts.LineChartSvg(points, color, 520, 105);
            c.Item().Svg(svg);
            c.Item().Text($"{Local(points.First().Time)} to {Local(points.Last().Time)}")
                .FontSize(8).FontColor(Colors.Grey.Darken1);

            // سطر يلخص التغيّر + شرح بسيط لمعنى الرسمة
            var first = points.First().Value;
            var last = points.Last().Value;
            var dir = last > first ? "up" : (last < first ? "down" : "no change");
            c.Item().Text($"Started at {first.ToString("0.##", Inv)}, now {last.ToString("0.##", Inv)} ({dir}). {note}")
                .FontSize(8.5f).FontColor(Colors.Grey.Darken1);
        });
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

    // الجملة اللي توضح إن Prediction توقع من النموذج
    private const string ForecastNote = "Prediction is the model's forecast for the next 7 days, not actual sales results.";

    // أحدث تاريخ بين سجل الترند (TrendHistory) والأدلة (TrendEvidence) بتوقيت UTC
    private static string DataUpdated(ReportData d)
    {
        var latest = DateTime.MinValue;

        foreach (var h in d.History)
        {
            var t = ToUtc(h.RecordedAt);
            if (t > latest) latest = t;
        }

        foreach (var e in d.Evidence)
        {
            DateTime? c = e.CheckedAt;
            if (c.HasValue && c.Value > latest) latest = c.Value;
        }

        return latest == DateTime.MinValue ? "-" : Local(latest);
    }

    // صفحات الموقع تعرض الوقت بتوقيت جهازك، فنخلي التقرير نفسه:
    // نحوّل UTC لتوقيتنا (+3 ساعات) ونكتبه بنظام 12 ساعة (مثلاً 4:49 PM) بدون أي كلمة توقيت
    private static string Local(DateTime? utc) =>
        utc.HasValue ? utc.Value.AddHours(3).ToString("yyyy-MM-dd h:mm tt", Inv) : "-";

    // التاريخ في التاريخ (TrendHistory) محفوظ بتوقيت محلي، نحوله لـ UTC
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
            // نمسح المحاولة الفاشلة من الذاكرة عشان ما تتكرر مع المحاولة الجاية
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    // عدد مرات المحاولة لما يفشل التصدير (DFD 5.10: Handle Export Failure)
    private const int MaxExportAttempts = 3;

    // نعيد محاولة تسجيل التقرير في Reports لو فشلت
    private async Task<bool> SaveReportWithRetryAsync(int userId, int trendId, string format, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxExportAttempts; attempt++)
        {
            if (await SaveReportAsync(userId, trendId, format, ct))
                return true;

            if (attempt < MaxExportAttempts)
                await Task.Delay(300, ct);
        }
        return false;
    }

    // رسالة خطأ ونرجع لصفحة التفاصيل
    private IActionResult Fail(int trendId, string message)
    {
        TempData["Error"] = message;
        return RedirectToAction("Details", "Trends", new { id = trendId });
    }

    // اسم الملف: اسم الترند + تاريخ اليوم بتوقيتنا (ونشيل الحروف الممنوعة في أسماء الملفات)
    private static string FileName(string trendName, string ext)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(trendName.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return $"Trend Report - {safe} - {DateTime.UtcNow.AddHours(3):yyyy-MM-dd}.{ext}";
    }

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