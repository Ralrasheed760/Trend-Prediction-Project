using System.Globalization;

namespace TrendPredictionWeb.Services;

// يكتب شرح "Understanding This Prediction" تلقائياً من الأرقام (بدون Gemini).
// يتولد وقت عرض الصفحة ولا ينحفظ في القاعدة.
public static class PredictionExplainer
{
    private const double FlatThresholdPercent = 1.0; // أقل من 1% نعتبره "ثابت"
    private const double LowConfidence = 0.5;        // أقل من 50% نحذّر
    private const double HighConfidence = 0.75;
    private const int StaleAfterHours = 48;

    private enum Dir { Down, Flat, Up }

    // نسخة decimal (لو الحقول في النموذج decimal?)
    public static string[] Explain(
        string? name, decimal? growthPercent, string? prediction,
        decimal? confidence, DateTime? lastUpdatedUtc)
        => Explain(name, (double?)growthPercent, prediction, (double?)confidence, lastUpdatedUtc);

    // النسخة الأساسية
    public static string[] Explain(
        string? name, double? growthPercent, string? prediction,
        double? confidence, DateTime? lastUpdatedUtc)
    {
        var predDir = ParsePrediction(prediction);
        if (predDir == null) return Array.Empty<string>(); // ما فيه توقع: ما نألف شرح

        var subject = string.IsNullOrWhiteSpace(name) ? "this keyword" : name.Trim();
        var paragraphs = new List<string>();

        if (growthPercent is double g)
        {
            var gd = g > FlatThresholdPercent ? Dir.Up
                   : g < -FlatThresholdPercent ? Dir.Down
                   : Dir.Flat;

            var growthText = gd switch
            {
                Dir.Down => $"Interest in {subject} declined by {Fmt(Math.Abs(g))}% over the analyzed historical period.",
                Dir.Up => $"Interest in {subject} grew by {Fmt(g)}% over the analyzed historical period.",
                _ => $"Interest in {subject} stayed almost flat over the analyzed historical period."
            };

            var predText = (gd, predDir) switch
            {
                (Dir.Down, "Increasing") => "However, the AI model predicts a possible increase over the next 7 days.",
                (Dir.Down, "Stable") => "The AI model predicts interest may stabilize over the next 7 days.",
                (Dir.Down, _) => "The AI model predicts the decline may continue over the next 7 days.",

                (Dir.Flat, "Increasing") => "The AI model predicts a possible increase over the next 7 days.",
                (Dir.Flat, "Stable") => "The AI model predicts interest will stay stable over the next 7 days.",
                (Dir.Flat, _) => "However, the AI model predicts a possible decrease over the next 7 days.",

                (Dir.Up, "Increasing") => "The AI model predicts the growth may continue over the next 7 days.",
                (Dir.Up, "Stable") => "The AI model predicts growth may slow and interest may stay stable over the next 7 days.",
                _ => "However, the AI model predicts a possible decrease over the next 7 days."
            };

            paragraphs.Add(growthText + " " + predText);

            // لو الاتجاهين مختلفين نوضح إنه مو تناقض
            var aligned = (gd == Dir.Down && predDir == "Decreasing")
                       || (gd == Dir.Flat && predDir == "Stable")
                       || (gd == Dir.Up && predDir == "Increasing");
            if (!aligned)
            {
                paragraphs.Add("These results are not contradictory: Growth describes historical changes, " +
                               "while Prediction estimates the future direction using multiple features.");
            }
        }
        else
        {
            // ما فيه Growth: نكتفي بالتوقع
            var only = predDir switch
            {
                "Increasing" => "a possible increase",
                "Decreasing" => "a possible decrease",
                _ => "stable interest"
            };
            paragraphs.Add($"The AI model predicts {only} for {subject} over the next 7 days.");
        }

        // الثقة (نتعامل مع 0..1 أو 0..100)
        if (confidence is double c)
        {
            var frac = c > 1.0 ? c / 100.0 : c;
            var pct = Fmt(frac * 100.0);

            if (frac < LowConfidence)
                paragraphs.Add($"Model confidence is {pct}%, which is relatively low, so treat this prediction with caution.");
            else if (frac < HighConfidence)
                paragraphs.Add($"Model confidence is {pct}%, which is moderate.");
            else
                paragraphs.Add($"Model confidence is {pct}%, which is high.");
        }

        // تحليل قديم أو ما انحدّث
        if (lastUpdatedUtc is DateTime last)
        {
            var age = DateTime.UtcNow - last;
            if (age.TotalHours > StaleAfterHours)
            {
                paragraphs.Add($"This analysis was last updated {(int)age.TotalDays} days ago " +
                               "and may not reflect the latest changes.");
            }
        }

        return paragraphs.ToArray();
    }

    // يطلع "Increasing" / "Stable" / "Decreasing" أو null لو غير معروف
    private static string? ParsePrediction(string? p) => p?.Trim().ToLowerInvariant() switch
    {
        "increasing" => "Increasing",
        "stable" => "Stable",
        "decreasing" => "Decreasing",
        _ => null
    };

    private static string Fmt(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}