using System.Globalization;
using System.Text;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.FastApi;

namespace TrendPredictionWeb.Services;

public record PeriodTrendDetail(Trend Trend, List<TrendHistory> History, List<TrendEvidence> Evidence, PredictDto? Predict);

public record PeriodReportData(
    string Type, DateTime Start, DateTime End,
    string CategoryName, string? PredictionFilter, int MinStrength,
    List<Trend> Trends, bool HasPrevious, Dictionary<string, int> PrevCategoryCounts,
    List<PeriodTrendDetail> Details);

public static class PeriodReportBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private const string ForecastNote = "Prediction is the model's forecast for the next 7 days, not actual sales results.";
    private const string Indigo = "#6366f1";

    public static string FileName(string type, string ext) =>
        $"{type} Trend Report - {DateTime.UtcNow.AddHours(3):yyyy-MM-dd}.{ext}";

    private static string Title(PeriodReportData d) => $"{d.Type} Trend Report";

    private static string PreviousLabel(string type) => type switch
    {
        "Daily" => "yesterday",
        "Monthly" => "the previous 30 days",
        "Yearly" => "the previous 365 days",
        _ => "the previous 7 days"
    };

    private static string PeriodText(PeriodReportData d) =>
        d.Type == "Daily"
            ? d.Start.ToString("d MMM yyyy", Inv)
            : $"{d.Start.ToString("d MMM yyyy", Inv)} - {d.End.ToString("d MMM yyyy", Inv)}";

    private static string FiltersText(PeriodReportData d)
    {
        var parts = new List<string> { d.CategoryName };
        if (!string.IsNullOrEmpty(d.PredictionFilter)) parts.Add(d.PredictionFilter);
        if (d.MinStrength > 0) parts.Add($"strength {d.MinStrength}/100 or more");
        return string.Join("  |  ", parts);
    }

    private static int Count(PeriodReportData d, string pred) =>
        d.Trends.Count(t => string.Equals(t.Prediction, pred, StringComparison.OrdinalIgnoreCase));

    private static List<string> SummaryLines(PeriodReportData d)
    {
        var lines = new List<string>();

        var top = d.Trends
            .GroupBy(t => t.Category?.Name ?? "-")
            .Select(g => new { Name = g.Key, Count = g.Count() })
            .OrderByDescending(x => x.Count).ThenBy(x => x.Name)
            .First();
        lines.Add($"{top.Name} is the top category with {top.Count} {(top.Count == 1 ? "trend" : "trends")}.");

        lines.Add($"{Count(d, "Increasing")} rising, {Count(d, "Stable")} steady, {Count(d, "Decreasing")} falling.");

        var startUtc = d.Start.ToUniversalTime();
        var newCount = d.Trends.Count(t => t.CreatedAt >= startUtc);
        if (newCount > 0)
            lines.Add($"{newCount} new {(newCount == 1 ? "trend" : "trends")} appeared in this period.");

        return lines;
    }

    private static List<string> ComparisonLines(PeriodReportData d)
    {
        var lines = new List<string>();

        if (!d.HasPrevious)
        {
            lines.Add("No data for " + PreviousLabel(d.Type) + " yet, so there is nothing to compare with.");
            return lines;
        }

        var now = d.Trends.GroupBy(t => t.Category?.Name ?? "-").ToDictionary(g => g.Key, g => g.Count());
        var names = now.Keys.Union(d.PrevCategoryCounts.Keys).OrderBy(n => n).ToList();

        foreach (var n in names)
        {
            var before = d.PrevCategoryCounts.TryGetValue(n, out var p) ? p : 0;
            var after = now.TryGetValue(n, out var c) ? c : 0;
            if (before == after) continue;
            lines.Add($"{n}: {before} -> {after} {(after == 1 ? "trend" : "trends")} ({(after > before ? "up" : "down")})");
        }

        if (lines.Count == 0)
            lines.Add("No change in the number of trends per category.");

        return lines;
    }

    public static byte[] BuildPdf(PeriodReportData d)
    {
        var summary = SummaryLines(d);
        var comparison = ComparisonLines(d);

        return Document.Create(doc =>
        {
            doc.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(30);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Text(Title(d)).FontSize(22).Bold();
                    col.Item().Text($"{PeriodText(d)}  |  {FiltersText(d)}").FontColor("#4b5563");
                    col.Item().Text($"Generated {Local(DateTime.UtcNow)}").FontSize(9).FontColor("#6b7280");

                    col.Item().Background("#eef2ff").Padding(12).Column(s =>
                    {
                        s.Spacing(4);
                        s.Item().Text("Summary").FontSize(13).Bold();
                        foreach (var line in summary)
                            s.Item().Text(line).FontSize(11);
                    });

                    col.Item().Background("#ecfdf5").Padding(12).Column(s =>
                    {
                        s.Spacing(4);
                        s.Item().Text("Compared with " + PreviousLabel(d.Type)).FontSize(13).Bold();
                        foreach (var line in comparison)
                            s.Item().Text(line).FontSize(11);
                    });

                    col.Item().Text("Trends in this report").FontSize(13).Bold();

                    col.Item().Row(r =>
                    {
                        r.RelativeItem(3).Text("Trend").Bold();
                        r.RelativeItem(2).Text("Category").Bold();
                        r.ConstantItem(80).Text("Prediction").Bold();
                        r.ConstantItem(60).AlignRight().Text("Strength").Bold();
                    });

                    foreach (var t in d.Trends.Take(40))
                    {
                        var color = PredColor(t.Prediction);
                        col.Item().BorderBottom(0.5f).BorderColor("#d1d5db").PaddingVertical(3).Row(r =>
                        {
                            r.RelativeItem(3).Text(t.Name);
                            r.RelativeItem(2).Text(t.Category?.Name ?? "-").FontColor("#6b7280");
                            r.ConstantItem(80).Text(t.Prediction ?? "-").FontColor(color).Bold();
                            r.ConstantItem(60).AlignRight().Text(X100(t.TrendScore) + " / 100");
                        });
                    }

                    if (d.Trends.Count > 40)
                        col.Item().Text($"... and {d.Trends.Count - 40} more trends.").FontColor("#6b7280");

                    col.Item().Text("Strength = Trend Strength out of 100. Closer to 100 means a stronger trend.")
                        .FontSize(8.5f).FontColor("#6b7280");
                    col.Item().Text("Note: " + ForecastNote).FontSize(8.5f).FontColor("#6b7280");
                });

                AddFooter(page);
            });

            for (var i = 0; i < d.Details.Count; i++)
            {
                var det = d.Details[i];
                var rank = i + 1;
                doc.Page(page => DetailPage(page, det, rank));
            }
        }).GeneratePdf();
    }

    private static void DetailPage(PageDescriptor page, PeriodTrendDetail det, int rank)
    {
        var t = det.Trend;
        var dirWord = TrendLook.PredKind(t.Prediction) == "up" ? "increase" : TrendLook.PredKind(t.Prediction) == "down" ? "decrease" : "stability";

        var shap = (det.Predict?.Explanation ?? new List<ShapItemDto>())
            .Where(x => x.ShapValue.HasValue && x.Feature != "sentiment")
            .OrderByDescending(x => Math.Abs(x.ShapValue!.Value))
            .Take(5)
            .ToList();

        var sent = SentimentOf(det.Evidence);

        var evidence = det.Evidence
            .GroupBy(e => e.DataSource?.SourceName ?? "-")
            .Select(g => g.First())
            .ToList();

        var points = det.History
            .Where(h => h.TrendScore.HasValue)
            .Select(h => new ChartPoint(ToUtc(h.RecordedAt), (double)h.TrendScore!.Value * 100))
            .OrderBy(p => p.Time)
            .ToList();

        var sentPoints = det.History
            .Where(h => h.SentimentScore.HasValue)
            .Select(h => new ChartPoint(ToUtc(h.RecordedAt), Convert.ToDouble(h.SentimentScore!.Value) * 100))
            .OrderBy(p => p.Time)
            .ToList();

        page.Size(PageSizes.A4);
        page.Margin(30);
        page.DefaultTextStyle(x => x.FontSize(10));

        page.Content().PaddingVertical(10).Column(col =>
        {
            col.Spacing(10);

            col.Item().Text($"Top trend #{rank}").FontColor("#6b7280");
            col.Item().Text(t.Name).FontSize(22).Bold();
            col.Item().Text(t.Category?.Name ?? "-").FontColor("#4b5563");

            col.Item().Row(row =>
            {
                row.Spacing(6);
                row.RelativeItem().Element(c => Stat(c, "Trend Strength", X100(t.TrendScore) + " / 100", TrendLook.StrengthWord(D(t.TrendScore))));
                row.RelativeItem().Element(c => Stat(c, "Confidence", X100(t.ConfidenceScore) + " / 100", TrendLook.ConfidenceWord(D(t.ConfidenceScore))));
                row.RelativeItem().Element(c => Stat(c, "Interest Change", TrendLook.ChangeWord(D(t.GrowthRate)), TrendLook.ChangeText(D(t.GrowthRate))));
                row.RelativeItem().Element(c => Stat(c, "Predicted Trend", t.Prediction == null ? "-" : TrendLook.PredLabel(t.Prediction), "next 7 days"));
            });

            col.Item().ShowEntire().Column(sec =>
            {
                sec.Spacing(6);
                sec.Item().Text("What Influenced This Prediction").FontSize(13).Bold();
                sec.Item().Text("The key factors and their impact on the prediction (based on SHAP).")
                    .FontSize(9).FontColor("#6b7280");

                if (shap.Count == 0)
                {
                    sec.Item().Text("Detailed explanation is not available right now.").FontColor("#6b7280");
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
                    var none = Math.Abs(v) < 0.0005;
                    var color = none ? "#9ca3af" : (v > 0 ? Indigo : "#ef4444");
                    var share = none ? 0.02 : Math.Abs(v) / max;
                    var word = none ? "No effect" : (v > 0 ? "Supports " + dirWord : "Works against it");

                    sec.Item().Row(r =>
                    {
                        r.RelativeItem().Text(Friendly(s.Feature)).Bold().FontSize(9);
                        r.ConstantItem(140).AlignRight().Text(word + (none ? "" : "  " + v.ToString("+0.000;-0.000", Inv))).FontSize(8.5f).FontColor(color);
                    });
                    sec.Item().Element(c => Bar(c, share, color));
                }

                sec.Item().Text("No effect = this factor did not push the prediction up or down.")
                    .FontSize(8.5f).FontColor("#6b7280");
            });

            col.Item().ShowEntire().Column(sec =>
            {
                sec.Spacing(6);
                sec.Item().Text("People's Pulse").FontSize(13).Bold();
                sec.Item().Text("How do people feel about this trend?").FontSize(9).FontColor("#6b7280");

                if (sent.Total == 0)
                {
                    sec.Item().Text("No opinion data yet.").FontColor("#6b7280");
                    return;
                }

                SentimentSection(sec, sent, sentPoints);
            });

            col.Item().ShowEntire().Column(sec =>
            {
                sec.Spacing(6);
                sec.Item().Text("How Trend Strength changed over time").FontSize(13).Bold();

                if (points.Count < 2)
                {
                    sec.Item().Text("Not enough history yet to draw a chart.").FontColor("#6b7280");
                    return;
                }

                sec.Item().Svg(ReportCharts.LineChartSvg(points, Indigo, 520, 110, "0"));
                sec.Item().Text($"Trend Strength (out of 100), {Local(points.First().Time)} to {Local(points.Last().Time)}")
                    .FontSize(8).FontColor("#6b7280");
            });

            col.Item().ShowEntire().Column(sec =>
            {
                sec.Spacing(6);
                sec.Item().Text("Sources").FontSize(13).Bold();

                if (evidence.Count == 0)
                {
                    sec.Item().Text("No evidence recorded.").FontColor("#6b7280");
                    return;
                }

                sec.Item().Text("Match shows how closely the latest news or video fits the keyword.")
                    .FontSize(9).FontColor("#6b7280");

                foreach (var e in evidence)
                {
                    var name = e.DataSource?.SourceName ?? "-";
                    var isGoogle = name.Contains("google", StringComparison.OrdinalIgnoreCase);

                    if (isGoogle)
                    {
                        sec.Item().Row(r =>
                        {
                            r.ConstantItem(105).Text(name).FontSize(9);
                            r.RelativeItem().Text("Matched").FontSize(9).FontColor("#16a34a");
                        });
                        continue;
                    }

                    var raw = (double)(e.EvidenceScore ?? 0m);
                    var norm = Math.Clamp(raw > 1 ? raw / 100.0 : raw, 0, 1);

                    sec.Item().Row(r =>
                    {
                        r.ConstantItem(105).Text(name).FontSize(9);
                        r.RelativeItem().Element(c => Bar(c, Math.Max(norm, 0.02), Indigo));
                        r.ConstantItem(70).AlignRight().Text($"{(norm * 100).ToString("0", Inv)}% match").FontSize(8.5f).FontColor("#6b7280");
                    });
                }
            });
        });

        AddFooter(page);
    }

    public static byte[] BuildCsv(PeriodReportData d)
    {
        var sb = new StringBuilder();

        sb.AppendLine("sep=,");
        sb.AppendLine(Csv(Title(d)));
        sb.AppendLine($"Period,{Csv(PeriodText(d))}");
        sb.AppendLine($"Filters,{Csv(FiltersText(d))}");
        sb.AppendLine($"Generated,{Local(DateTime.UtcNow)}");
        sb.AppendLine($"Note,{Csv(ForecastNote)}");
        sb.AppendLine();

        sb.AppendLine("Summary");
        foreach (var l in SummaryLines(d)) sb.AppendLine(Csv(l));
        sb.AppendLine();

        sb.AppendLine("Comparison");
        foreach (var l in ComparisonLines(d)) sb.AppendLine(Csv(l));
        sb.AppendLine();

        sb.AppendLine("Trend,Category,Prediction,Trend Strength (0-100),Confidence (0-100),Interest Change %");
        foreach (var t in d.Trends)
            sb.AppendLine($"{Csv(t.Name)},{Csv(t.Category?.Name)},{Csv(t.Prediction)},{X100(t.TrendScore)},{X100(t.ConfidenceScore)},{Num(t.GrowthRate, "0.0")}");

        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    private record SentimentSummary(int Pos, int Neu, int Neg, int Total, int PosPct, int NeuPct, int NegPct);

    private static SentimentSummary SentimentOf(IEnumerable<TrendEvidence> evidence)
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
            r.ConstantItem(120).Svg(ReportCharts.DonutSvg(s.PosPct, s.NeuPct, s.NegPct, topPct + "%", topLabel, topColor, 120));

            r.RelativeItem(1).PaddingLeft(10).AlignMiddle().Column(rows =>
            {
                rows.Spacing(6);
                SentimentRow(rows, "Positive", s.PosPct, ReportCharts.Positive);
                SentimentRow(rows, "Neutral", s.NeuPct, ReportCharts.Neutral);
                SentimentRow(rows, "Negative", s.NegPct, ReportCharts.Negative);
            });

            r.RelativeItem(1.2f).PaddingLeft(14).Column(chart =>
            {
                chart.Spacing(2);
                chart.Item().Text("Over time").FontSize(9).Bold();

                if (sentPoints.Count < 2)
                {
                    chart.Item().Text("Not enough history yet to draw a chart.").FontSize(8.5f).FontColor("#6b7280");
                    return;
                }

                chart.Item().Svg(ReportCharts.LineChartSvg(sentPoints, Indigo, 240, 100, "0", -100, 100, 0));
                chart.Item().Text("Above 0 = positive  |  Below 0 = negative")
                    .FontSize(7.5f).FontColor("#6b7280");
            });
        });
    }

    private static void SentimentRow(ColumnDescriptor rows, string label, int pct, string color)
    {
        rows.Item().Row(r =>
        {
            r.ConstantItem(60).Text(label).FontSize(9);
            r.RelativeItem().Element(c => SentimentBar(c, pct, color));
            r.ConstantItem(36).AlignRight().Text($"{pct}%").FontSize(9).FontColor("#6b7280");
        });
    }

    private static void SentimentBar(IContainer c, int pct, string color)
    {
        c.PaddingVertical(3).Row(r =>
        {
            if (pct <= 0)
            {
                r.RelativeItem().Height(8).Background("#e5e7eb");
                return;
            }
            if (pct >= 100)
            {
                r.RelativeItem().Height(8).Background(color);
                return;
            }
            r.RelativeItem(pct).Height(8).Background(color);
            r.RelativeItem(100 - pct).Height(8).Background("#e5e7eb");
        });
    }

    private static string Friendly(string? raw)
    {
        var k = (raw ?? "").ToLowerInvariant();
        if (k.Contains("volume")) return "Search Interest";
        if (k.Contains("growth")) return "Past Growth";
        if (k.Contains("veloc")) return "Spread Speed";
        if (k.Contains("engag")) return "Audience Engagement";
        if (k.Contains("senti")) return "Audience Opinion";
        if (k.Contains("relev")) return "Keyword Match";
        if (k.Contains("hist")) return "Past Performance";
        return raw ?? "-";
    }

    private static double? D(decimal? v) => v.HasValue ? (double?)Convert.ToDouble(v.Value) : null;

    private static string X100(decimal? v) =>
        v.HasValue ? Math.Round(v.Value * 100, 0, MidpointRounding.AwayFromZero).ToString("0", Inv) : "-";

    private static string PredColor(string? p) =>
        string.Equals(p, "Increasing", StringComparison.OrdinalIgnoreCase) ? "#16a34a"
        : string.Equals(p, "Decreasing", StringComparison.OrdinalIgnoreCase) ? "#dc2626"
        : "#6b7280";

    private static void AddFooter(PageDescriptor page)
    {
        page.Footer().AlignCenter().Text(x =>
        {
            x.Span("Page ");
            x.CurrentPageNumber();
            x.Span(" of ");
            x.TotalPages();
        });
    }

    private static void Stat(IContainer c, string label, string value, string sub)
    {
        c.Border(1).BorderColor("#d1d5db").Padding(8).Column(col =>
        {
            col.Item().Text(label).FontSize(9).FontColor("#6b7280");
            col.Item().Text(value).FontSize(13).Bold();
            col.Item().Text(sub).FontSize(9).FontColor("#6b7280");
        });
    }

    private static void Bar(IContainer c, double share, string color)
    {
        share = Math.Clamp(share, 0.02, 0.98);
        c.PaddingVertical(3).Row(r =>
        {
            r.RelativeItem((float)share).Height(8).Background(color);
            r.RelativeItem((float)(1 - share)).Height(8).Background("#e5e7eb");
        });
    }

    private static string Local(DateTime? utc) =>
        utc.HasValue ? utc.Value.AddHours(3).ToString("yyyy-MM-dd h:mm tt", Inv) : "-";

    private static DateTime ToUtc(DateTime d) =>
        DateTime.SpecifyKind(d, DateTimeKind.Local).ToUniversalTime();

    private static string Num(decimal? v, string fmt = "0.00") =>
        v.HasValue ? v.Value.ToString(fmt, Inv) : "-";

    private static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if ("=+-@".Contains(value[0])) value = "'" + value;
        return "\"" + value.Replace("\"", "\"\"") + "\"";
    }
}