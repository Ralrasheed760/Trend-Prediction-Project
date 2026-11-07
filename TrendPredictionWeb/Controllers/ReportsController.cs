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
    private const string Indigo = "#6366f1";

    public ReportsController(TrendPredictionDbContext db, FastApiClient api)
    {
        _db = db;
        _api = api;
    }

    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        ViewBag.Categories = await _db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            ViewBag.History = await _db.PeriodReports
                .AsNoTracking()
                .Where(r => r.UserId == userId)
                .OrderByDescending(r => r.GeneratedAt)
                .Take(10)
                .Select(r => new PeriodReport
                {
                    PeriodReportId = r.PeriodReportId,
                    ReportType = r.ReportType,
                    CategoryId = r.CategoryId,
                    Prediction = r.Prediction,
                    MinStrength = r.MinStrength,
                    Format = r.Format,
                    GeneratedAt = r.GeneratedAt,
                    FileName = r.FileName
                })
                .ToListAsync(ct);
        }

        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(
        string? type, int? categoryId, string? prediction,
        int minStrength, string? format, CancellationToken ct)
    {
        type = (type is "Daily" or "Monthly" or "Yearly") ? type : "Weekly";
        format = string.Equals(format, "CSV", StringComparison.OrdinalIgnoreCase) ? "CSV" : "PDF";
        prediction = (prediction is "Increasing" or "Stable" or "Decreasing") ? prediction : null;
        minStrength = Math.Clamp(minStrength, 0, 100);

        var days = type == "Daily" ? 1 : type == "Monthly" ? 30 : type == "Yearly" ? 365 : 7;
        var end = DateTime.Now;
        var start = DateTime.Today.AddDays(-(days - 1));
        var prevStart = start.AddDays(-days);

        if (type == "Yearly")
        {
            var firstRecord = await _db.TrendHistories
                .AsNoTracking()
                .MinAsync(h => (DateTime?)h.RecordedAt, ct);

            if (firstRecord == null || firstRecord.Value > DateTime.Today.AddDays(-365))
            {
                TempData["Error"] = "Yearly reports are not available yet. A full year of data has not been collected so far. Try Daily, Weekly or Monthly.";
                return RedirectToAction(nameof(Index));
            }
        }

        var categoryName = "All Categories";
        if (categoryId.HasValue)
        {
            categoryName = (await _db.Categories.AsNoTracking()
                .FirstOrDefaultAsync(c => c.CategoryId == categoryId.Value, ct))?.Name ?? "-";
        }

        var trends = await LoadPeriodTrendsAsync(start, end, categoryId, prediction, minStrength, ct);
        if (trends.Count == 0)
        {
            var periodText = type == "Daily" ? "today"
                : "the last " + days + " days";
            var filters = new List<string>();
            if (categoryId.HasValue) filters.Add("category \"" + categoryName + "\"");
            if (prediction != null) filters.Add("prediction \"" + prediction + "\"");
            if (minStrength > 0) filters.Add("minimum trend strength " + minStrength);

            TempData["Error"] = filters.Count > 0
                ? "No trends matched " + string.Join(", ", filters) + " for " + periodText + ". Try removing or relaxing a filter."
                : "There is no trend data for " + periodText + " yet, so try a longer period.";
            return RedirectToAction(nameof(Index));
        }

        var prevTrends = await LoadPeriodTrendsAsync(prevStart, start, categoryId, prediction, minStrength, ct);
        var prevCounts = prevTrends
            .GroupBy(t => t.Category?.Name ?? "-")
            .ToDictionary(g => g.Key, g => g.Count());

        var details = new List<PeriodTrendDetail>();
        if (format == "PDF")
        {
            var loaded = new List<ReportData>();
            foreach (var t in trends.Take(5))
            {
                var rd = await LoadDataAsync(t.TrendId, false, ct);
                if (rd != null)
                    loaded.Add(rd);
            }

            var predictTasks = loaded.Select(async rd =>
            {
                try
                {
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    cts.CancelAfter(TimeSpan.FromSeconds(15));
                    return await _api.GetPredictionAsync(Convert.ToInt32(rd.Trend.CategoryId), rd.Trend.Name, cts.Token);
                }
                catch (Exception)
                {
                    return null;
                }
            }).ToList();

            var predictions = await Task.WhenAll(predictTasks);

            for (var i = 0; i < loaded.Count; i++)
                details.Add(new PeriodTrendDetail(loaded[i].Trend, loaded[i].History, loaded[i].Evidence, predictions[i]));
        }

        var data = new PeriodReportData(
            type, start, end, categoryName, prediction, minStrength,
            trends, prevTrends.Count > 0, prevCounts, details);

        try
        {
            var isCsv = format == "CSV";
            var bytes = isCsv ? PeriodReportBuilder.BuildCsv(data) : PeriodReportBuilder.BuildPdf(data);
            var fileName = PeriodReportBuilder.FileName(type, isCsv ? "csv" : "pdf");
            var contentType = isCsv ? "text/csv" : "application/pdf";

            if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
                await SavePeriodReportWithRetryAsync(userId, type, categoryId, prediction, minStrength, format, fileName, bytes, ct);

            return File(bytes, contentType, fileName);
        }
        catch (Exception)
        {
            TempData["Error"] = "We could not build the report file. Please try again in a moment.";
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> DownloadPeriod(int id, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Challenge();

        var r = await _db.PeriodReports
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.PeriodReportId == id && x.UserId == userId, ct);

        if (r == null)
            return NotFound();

        var contentType = r.Format == "CSV" ? "text/csv" : "application/pdf";
        return File(r.FileData, contentType, r.FileName);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeletePeriod(int id, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Challenge();

        var deleted = await _db.PeriodReports
            .Where(x => x.PeriodReportId == id && x.UserId == userId)
            .ExecuteDeleteAsync(ct);

        return deleted == 0 ? NotFound() : Ok();
    }

    private async Task<bool> SavePeriodReportAsync(int userId, string type, int? categoryId, string? prediction,
        int minStrength, string format, string fileName, byte[] bytes, CancellationToken ct)
    {
        try
        {
            _db.PeriodReports.Add(new PeriodReport
            {
                UserId = userId,
                ReportType = type,
                CategoryId = categoryId,
                Prediction = prediction,
                MinStrength = minStrength,
                Format = format,
                GeneratedAt = DateTime.Now,
                FileName = fileName,
                FileData = bytes
            });
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (Exception)
        {
            foreach (var e in _db.ChangeTracker.Entries<PeriodReport>().ToList())
                e.State = EntityState.Detached;
            return false;
        }
    }

    private async Task<bool> SavePeriodReportWithRetryAsync(int userId, string type, int? categoryId, string? prediction,
        int minStrength, string format, string fileName, byte[] bytes, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= MaxExportAttempts; attempt++)
        {
            if (await SavePeriodReportAsync(userId, type, categoryId, prediction, minStrength, format, fileName, bytes, ct))
                return true;

            if (attempt < MaxExportAttempts)
                await Task.Delay(300, ct);
        }
        return false;
    }

    private async Task<List<Trend>> LoadPeriodTrendsAsync(
        DateTime from, DateTime to, int? categoryId, string? prediction, int minStrength, CancellationToken ct)
    {
        var ids = await _db.TrendHistories
            .AsNoTracking()
            .Where(h => h.RecordedAt >= from && h.RecordedAt < to)
            .Select(h => h.TrendId)
            .Distinct()
            .ToListAsync(ct);

        IQueryable<Trend> q = _db.Trends
            .AsNoTracking()
            .Include(t => t.Category)
            .Where(t => ids.Contains(t.TrendId) && t.ValidationStatus == "Validated" && t.Prediction != null);

        if (categoryId.HasValue)
            q = q.Where(t => t.CategoryId == categoryId.Value);

        if (prediction != null)
            q = q.Where(t => t.Prediction == prediction);

        if (minStrength > 0)
        {
            var min = minStrength / 100m;
            q = q.Where(t => t.TrendScore != null && t.TrendScore >= min);
        }

        return await q.OrderByDescending(t => t.TrendScore).ToListAsync(ct);
    }

    private record ReportData(Trend Trend, List<TrendEvidence> Evidence, List<TrendHistory> History, PredictDto? Predict);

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

        sb.AppendLine("sep=,");
        sb.AppendLine("Trend Report");
        sb.AppendLine($"Trend,{Csv(t.Name)}");
        sb.AppendLine($"Category,{Csv(t.Category?.Name)}");
        sb.AppendLine($"Prediction,{Csv(t.Prediction)}");
        sb.AppendLine($"Trend Strength,{Pts(t.TrendScore)} / 100 ({TrendLook.StrengthWord(D(t.TrendScore))})");
        sb.AppendLine($"Confidence,{Pts(t.ConfidenceScore)} / 100 ({TrendLook.ConfidenceWord(D(t.ConfidenceScore))})");
        sb.AppendLine($"Interest Change,{TrendLook.ChangeWord(D(t.GrowthRate))} ({TrendLook.ChangeText(D(t.GrowthRate))})");
        sb.AppendLine($"Generated,{Local(DateTime.UtcNow)}");
        sb.AppendLine($"Data last updated,{DataUpdated(data)}");
        sb.AppendLine($"Note,{Csv(ForecastNote)}");
        sb.AppendLine();

        var s = Sentiment(data.Evidence);
        sb.AppendLine("People's Pulse");
        sb.AppendLine("Opinion,Share %,Items");
        sb.AppendLine($"Positive,{s.PosPct},{s.Pos}");
        sb.AppendLine($"Neutral,{s.NeuPct},{s.Neu}");
        sb.AppendLine($"Negative,{s.NegPct},{s.Neg}");
        sb.AppendLine();

        sb.AppendLine("Sources");
        sb.AppendLine("Source,Match (0-1),Checked");
        foreach (var e in data.Evidence)
        {
            var isGoogle = (e.DataSource?.SourceName ?? "").Contains("google", StringComparison.OrdinalIgnoreCase);
            var match = isGoogle ? "" : Num(e.EvidenceScore);
            sb.AppendLine($"{Csv(e.DataSource?.SourceName)},{match},{Local(e.CheckedAt)}");
        }
        sb.AppendLine();

        sb.AppendLine("History");
        sb.AppendLine("Recorded,Trend Strength (0-100),Confidence (0-100),Interest Change %");
        foreach (var h in data.History)
            sb.AppendLine($"{Local(ToUtc(h.RecordedAt))},{Num(h.TrendScore * 100, "0")},{Num(h.ConfidenceScore * 100, "0")},{Num(h.GrowthRate, "0.0")}");

        if (!await SaveReportWithRetryAsync(userId, trendId, "CSV", ct))
            return Fail(trendId, "Report export failed. Please try again later.");

        var bytes = Encoding.UTF8.GetPreamble()
            .Concat(Encoding.UTF8.GetBytes(sb.ToString()))
            .ToArray();

        return File(bytes, "text/csv", FileName(data.Trend.Name, "csv"));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportPdf(int trendId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Challenge();

        var data = await LoadDataAsync(trendId, true, ct);
        if (data == null) return NotFound();

        if (data.Evidence.Count == 0 && data.History.Count == 0)
            return Fail(trendId, "Insufficient data available for export.");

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

    private record SentimentSummary(int Pos, int Neu, int Neg, int Total, int PosPct, int NeuPct, int NegPct);

    private static SentimentSummary Sentiment(IEnumerable<TrendEvidence> evidence)
    {
        var labels = evidence
            .Select(e => e.ProcessedData?.Sentiment?.ToLowerInvariant())
            .Where(s => s != null)
            .ToList();

        var pos = labels.Count(s => s == "positive");
        var neu = labels.Count(s => s == "neutral");
        var neg = labels.Count(s => s == "negative");
        var total = pos + neu + neg;

        var posPct = total == 0 ? 0 : (int)Math.Round(pos * 100.0 / total, MidpointRounding.AwayFromZero);
        var negPct = total == 0 ? 0 : (int)Math.Round(neg * 100.0 / total, MidpointRounding.AwayFromZero);
        var neuPct = total == 0 ? 0 : Math.Max(0, 100 - posPct - negPct);

        return new SentimentSummary(pos, neu, neg, total, posPct, neuPct, negPct);
    }

    private static void SentimentSection(ColumnDescriptor sec, SentimentSummary s, List<ChartPoint> sentPoints)
    {
        var topLabel = "Neutral";
        var topPct = s.NeuPct;
        var topColor = "#6c757d";
        if (s.PosPct >= s.NeuPct && s.PosPct >= s.NegPct) { topLabel = "Positive"; topPct = s.PosPct; topColor = "#2f9e68"; }
        else if (s.NegPct > s.NeuPct) { topLabel = "Negative"; topPct = s.NegPct; topColor = "#d6455d"; }

        sec.Item().Row(r =>
        {
            r.ConstantItem(130).Svg(ReportCharts.DonutSvg(s.PosPct, s.NeuPct, s.NegPct, topPct + "%", topLabel, topColor, 130));
            r.RelativeItem().PaddingLeft(16).AlignMiddle().Column(rows =>
            {
                rows.Spacing(6);
                SentimentRow(rows, "Positive", s.PosPct, ReportCharts.Positive);
                SentimentRow(rows, "Neutral", s.NeuPct, ReportCharts.Neutral);
                SentimentRow(rows, "Negative", s.NegPct, ReportCharts.Negative);
            });
        });

        sec.Item().Text($"Most people sound {topLabel.ToLowerInvariant()} ({topPct}%), based on {s.Total} news and video items.")
            .FontSize(8.5f).FontColor(Colors.Grey.Darken1);

        sec.Item().PaddingTop(4).Text("Over time").Bold();
        if (sentPoints.Count < 2)
        {
            sec.Item().Text("Not enough history yet to draw a chart.").FontColor(Colors.Grey.Darken1);
            return;
        }

        sec.Item().Svg(ReportCharts.LineChartSvg(sentPoints, Indigo, 520, 105, "0", -100, 100, 0));
        sec.Item().Text("Above 0 = positive  |  Near 0 = neutral  |  Below 0 = negative")
            .FontSize(8).FontColor(Colors.Grey.Darken1);
    }

    private static void SentimentRow(ColumnDescriptor rows, string label, int pct, string color)
    {
        rows.Item().Row(r =>
        {
            r.ConstantItem(60).Text(label).FontSize(9);
            r.RelativeItem().Element(c => SentimentBar(c, pct, color));
            r.ConstantItem(36).AlignRight().Text($"{pct}%").FontSize(9).FontColor(Colors.Grey.Darken1);
        });
    }

    private static void SentimentBar(IContainer c, int pct, string color)
    {
        c.PaddingVertical(3).Row(r =>
        {
            if (pct <= 0)
            {
                r.RelativeItem().Height(8).Background(Colors.Grey.Lighten3);
                return;
            }
            if (pct >= 100)
            {
                r.RelativeItem().Height(8).Background(color);
                return;
            }
            r.RelativeItem(pct).Height(8).Background(color);
            r.RelativeItem(100 - pct).Height(8).Background(Colors.Grey.Lighten3);
        });
    }

    private static byte[] BuildPdf(ReportData data)
    {
        var t = data.Trend;
        var p = data.Predict;
        var dirWord = TrendLook.PredKind(t.Prediction) == "up" ? "increase" : TrendLook.PredKind(t.Prediction) == "down" ? "decrease" : "stability";

        var lastGrowth = data.History.LastOrDefault(h => h.GrowthRate.HasValue)?.GrowthRate;

        var scorePoints = Points(data.History, h => h.TrendScore, 100);
        var growthPoints = Points(data.History, h => h.GrowthRate, 1);
        var confPoints = Points(data.History, h => h.ConfidenceScore, 100);

        var sentPoints = data.History
            .Where(h => h.SentimentScore.HasValue)
            .Select(h => new ChartPoint(ToUtc(h.RecordedAt), Convert.ToDouble(h.SentimentScore!.Value) * 100))
            .OrderBy(x => x.Time)
            .ToList();

        var shap = (p?.Explanation ?? new List<ShapItemDto>())
            .Where(x => x.ShapValue.HasValue && x.Feature != "sentiment")
            .OrderByDescending(x => Math.Abs(x.ShapValue!.Value))
            .ToList();

        var sent = Sentiment(data.Evidence);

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

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(8);

                    col.Item().Column(head =>
                    {
                        head.Item().Text("Trend Report").FontSize(20).Bold();
                        head.Item().Text($"Generated {Local(DateTime.UtcNow)}")
                            .FontColor(Colors.Grey.Darken1);
                    });

                    col.Item().Text(t.Name).FontSize(16).Bold();
                    col.Item().Text($"Category: {t.Category?.Name ?? "-"}");
                    if (!string.IsNullOrWhiteSpace(t.Description))
                        col.Item().Text(t.Description).FontColor(Colors.Grey.Darken2);

                    col.Item().Row(row =>
                    {
                        row.Spacing(6);
                        row.RelativeItem().Element(c => Stat(c, "Trend Strength", Pts(t.TrendScore) + " / 100", TrendLook.StrengthWord(D(t.TrendScore))));
                        row.RelativeItem().Element(c => Stat(c, "Confidence", Pts(t.ConfidenceScore) + " / 100", TrendLook.ConfidenceWord(D(t.ConfidenceScore))));
                        row.RelativeItem().Element(c => Stat(c, "Interest Change", TrendLook.ChangeWord(D(lastGrowth)), TrendLook.ChangeText(D(lastGrowth))));
                        row.RelativeItem().Element(c => Stat(c, "Predicted Trend", t.Prediction == null ? "-" : TrendLook.PredLabel(t.Prediction), "next 7 days"));
                    });

                    col.Item().Text($"Data last updated: {DataUpdated(data)}")
                        .FontSize(9).FontColor(Colors.Grey.Darken1);
                    col.Item().Text("Note: " + ForecastNote)
                        .FontSize(9).FontColor(Colors.Grey.Darken1);

                    col.Item().ShowEntire().Background("#f5f7ff").Border(1).BorderColor("#e0e7ff").Padding(12).Column(box =>
                    {
                        box.Spacing(6);
                        box.Item().Text("Understanding This Prediction").FontSize(13).Bold();
                        box.Item().Text(BuildSummary(t, shap)).LineHeight(1.3f);
                    });

                    col.Item().ShowEntire().Column(sec =>
                    {
                        sec.Spacing(8);
                        sec.Item().Text("How It Changed Over Time").FontSize(13).Bold();
                        ChartBlock(sec, "Trend Strength (0 to 100)", scorePoints, "0", "How strong the trend is. Higher means a stronger trend.");
                        ChartBlock(sec, "Interest Change (%)", growthPoints, "0.0", "How much interest changed over the period. Negative means interest is falling.");
                        ChartBlock(sec, "Confidence (0 to 100)", confPoints, "0", "How certain the model is about its prediction.");
                    });

                    col.Item().ShowEntire().Column(sec =>
                    {
                        sec.Spacing(8);
                        sec.Item().Text("What Influenced This Prediction").FontSize(13).Bold();
                        sec.Item().Text("The key factors and their impact on the prediction (based on SHAP).")
                            .FontSize(9).FontColor(Colors.Grey.Darken1);

                        if (shap.Count == 0)
                        {
                            sec.Item().Text("Detailed explanation is not available right now.")
                                .FontColor(Colors.Grey.Darken1);
                            return;
                        }

                        sec.Item().Row(legend =>
                        {
                            legend.ConstantItem(8).AlignMiddle().Height(8).Background(Indigo);
                            legend.AutoItem().PaddingLeft(4).PaddingRight(16)
                                .Text("Supports the prediction (" + (t.Prediction ?? "-") + ")");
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
                            var color = none ? "#9ca3af" : (v > 0 ? Indigo : "#ef4444");
                            var share = none ? 0.02 : Math.Abs(v) / max;
                            var label = none ? "No effect" : (v > 0 ? "Supports " + dirWord + " " : "Works against it ") + v.ToString("+0.000;-0.000", Inv);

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

                        sec.Item().Text("No effect = this factor did not push the prediction up or down. The value (now) is the real measurement; the effect shows how much the factor pushed the prediction.")
                            .FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                    });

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

                    col.Item().ShowEntire().Column(sec =>
                    {
                        sec.Spacing(6);
                        sec.Item().Text("People's Pulse").FontSize(13).Bold();
                        sec.Item().Text("How do people feel about this trend?")
                            .FontSize(9).FontColor(Colors.Grey.Darken1);

                        if (sent.Total == 0)
                        {
                            sec.Item().Text("No opinion data yet.").FontColor(Colors.Grey.Darken1);
                            return;
                        }

                        SentimentSection(sec, sent, sentPoints);
                    });

                    col.Item().ShowEntire().Column(sec =>
                    {
                        sec.Spacing(6);
                        sec.Item().Text("Sources").FontSize(13).Bold();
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

                            if (isGoogle)
                            {
                                sec.Item().Row(row =>
                                {
                                    row.ConstantItem(105).Text(e.DataSource?.SourceName ?? "-").FontSize(9);
                                    row.RelativeItem().Text("Matched").FontSize(9).FontColor("#16a34a");
                                });
                                continue;
                            }

                            var raw = (double)(e.EvidenceScore ?? 0m);
                            var norm = Math.Clamp(raw > 1 ? raw / 100.0 : raw, 0, 1);

                            sec.Item().Row(row =>
                            {
                                row.ConstantItem(105).Text(e.DataSource?.SourceName ?? "-").FontSize(9);
                                row.RelativeItem().Element(c => Bar(c, Math.Max(norm, 0.02), Indigo));
                                row.ConstantItem(70).AlignRight().Text($"{(norm * 100).ToString("0", Inv)}% match").FontSize(8.5f).FontColor(Colors.Grey.Darken1);
                            });
                        }
                    });
                });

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

    private static string BuildSummary(Trend t, List<ShapItemDto> shap)
    {
        var sb = new StringBuilder();
        sb.Append($"Our model expects \"{t.Name}\" to be {(t.Prediction ?? "unknown").ToLowerInvariant()} over the next 7 days");
        if (t.ConfidenceScore.HasValue)
            sb.Append($", with {TrendLook.ConfidenceWord(D(t.ConfidenceScore)).ToLowerInvariant()} confidence");
        sb.Append(". ");

        var toward = shap.Where(x => x.ShapValue > 0.0005).Take(2).Select(x => Describe(x.Feature).Title).ToList();
        var away = shap.Where(x => x.ShapValue < -0.0005).Take(1).Select(x => Describe(x.Feature).Title).ToList();

        if (toward.Count > 0)
            sb.Append("The main reasons: " + string.Join(" and ", toward) + ". ");
        if (away.Count > 0)
            sb.Append("Worked against it: " + string.Join(", ", away) + ".");

        return sb.ToString();
    }

    private static (string Title, string Meaning) Describe(string? raw)
    {
        var k = (raw ?? "").ToLowerInvariant();
        if (k.Contains("volume")) return ("Search Interest", "How popular the keyword is in Google searches right now (0 to 100).");
        if (k.Contains("growth")) return ("Past Growth", "How much interest changed from the first reading to the latest one.");
        if (k.Contains("veloc")) return ("Spread Speed", "How fast the search interest is moving up or down.");
        if (k.Contains("engag")) return ("Audience Engagement", "How much people interact (likes, comments) with related videos.");
        if (k.Contains("senti")) return ("Sentiment", "Whether news and videos talk about it in a positive or negative way.");
        if (k.Contains("relev")) return ("Keyword Match", "How closely the news and videos match the keyword.");
        if (k.Contains("hist")) return ("Past Performance", "On average, how interest moved in the past. Above 0 means it usually rose, below 0 means it usually fell.");
        return (raw ?? "-", "A factor the model used.");
    }

    private static string ValueNow(ShapItemDto s)
    {
        if (!s.Value.HasValue) return "-";
        var v = s.Value.Value;
        var k = (s.Feature ?? "").ToLowerInvariant();
        if (k.Contains("growth")) return v.ToString("0.0", Inv) + "%";
        return Math.Abs(v) >= 1 ? v.ToString("0.##", Inv) : v.ToString("0.###", Inv);
    }

    private static void ChartBlock(ColumnDescriptor col, string title, List<ChartPoint> points, string fmt, string note)
    {
        col.Item().ShowEntire().Column(c =>
        {
            c.Item().Text(title).Bold();
            if (points.Count < 2)
            {
                c.Item().Text("Not enough history yet to draw a chart.").FontColor(Colors.Grey.Darken1);
                return;
            }

            var svg = ReportCharts.LineChartSvg(points, Indigo, 520, 105, fmt);
            c.Item().Svg(svg);
            c.Item().Text($"{Local(points.First().Time)} to {Local(points.Last().Time)}")
                .FontSize(8).FontColor(Colors.Grey.Darken1);

            var first = points.First().Value;
            var last = points.Last().Value;
            var dir = last > first ? "up" : (last < first ? "down" : "no change");
            c.Item().Text($"Started at {first.ToString(fmt, Inv)}, now {last.ToString(fmt, Inv)} ({dir}). {note}")
                .FontSize(8.5f).FontColor(Colors.Grey.Darken1);
        });
    }

    private static void Bar(IContainer c, double share, string color)
    {
        share = Math.Clamp(share, 0.02, 0.98);
        c.PaddingVertical(3).Row(r =>
        {
            r.RelativeItem((float)share).Height(8).Background(color);
            r.RelativeItem((float)(1 - share)).Height(8).Background(Colors.Grey.Lighten3);
        });
    }

    private static void Stat(IContainer c, string label, string value, string sub)
    {
        c.Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(col =>
        {
            col.Item().Text(label).FontSize(9).FontColor(Colors.Grey.Darken1);
            col.Item().Text(value).FontSize(13).Bold();
            col.Item().Text(sub).FontSize(9).FontColor(Colors.Grey.Darken1);
        });
    }

    private static List<ChartPoint> Points(IEnumerable<TrendHistory> history, Func<TrendHistory, decimal?> pick, double scale)
    {
        return history
            .Where(h => pick(h).HasValue)
            .Select(h => new ChartPoint(ToUtc(h.RecordedAt), (double)pick(h)!.Value * scale))
            .OrderBy(p => p.Time)
            .ToList();
    }

    private const string ForecastNote = "Prediction is the model's forecast for the next 7 days, not actual sales results.";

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

    private static string Local(DateTime? utc) =>
        utc.HasValue ? utc.Value.AddHours(3).ToString("yyyy-MM-dd h:mm tt", Inv) : "-";

    private static DateTime ToUtc(DateTime? d) =>
        d.HasValue ? DateTime.SpecifyKind(d.Value, DateTimeKind.Local).ToUniversalTime() : DateTime.MinValue;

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
            .Include(e => e.ProcessedData)
            .Where(e => e.TrendId == trendId)
            .OrderByDescending(e => e.CheckedAt)
            .ToListAsync(ct);

        var history = await _db.TrendHistories
            .AsNoTracking()
            .Where(h => h.TrendId == trendId)
            .OrderByDescending(h => h.RecordedAt)
            .Take(30)
            .ToListAsync(ct);

        history.Reverse();

        PredictDto? predict = null;
        if (withPredict)
        {
            predict = await _api.GetPredictionAsync(Convert.ToInt32(trend.CategoryId), trend.Name, ct);
        }

        return new ReportData(trend, evidence, history, predict);
    }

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
            _db.ChangeTracker.Clear();
            return false;
        }
    }

    private const int MaxExportAttempts = 3;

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

    private IActionResult Fail(int trendId, string message)
    {
        TempData["Error"] = message;
        return RedirectToAction("Details", "Trends", new { id = trendId });
    }

    private static string FileName(string trendName, string ext)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var safe = new string(trendName.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        return $"Trend Report - {safe} - {DateTime.UtcNow.AddHours(3):yyyy-MM-dd}.{ext}";
    }

    private static string Num(decimal? v, string fmt = "0.00") =>
        v.HasValue ? v.Value.ToString(fmt, Inv) : "-";

    private static double? D(decimal? v) => v.HasValue ? (double?)Convert.ToDouble(v.Value) : null;

    private static string Pts(decimal? v) => TrendLook.Points(D(v))?.ToString() ?? "-";

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}