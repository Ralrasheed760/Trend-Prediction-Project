using System.Globalization;

namespace TrendPredictionWeb.Services;

public static class PredictionExplainer
{
    private const double FlatThresholdPercent = 1.0;
    private const double LowConfidence = 0.5;
    private const double HighConfidence = 0.65;
    private const int StaleAfterHours = 48;

    private enum Dir { Down, Flat, Up }

    public static string[] Explain(
        string? name, decimal? growthPercent, string? prediction,
        decimal? confidence, DateTime? lastUpdatedUtc)
        => Explain(name, (double?)growthPercent, prediction, (double?)confidence, lastUpdatedUtc);

    public static string[] Explain(
        string? name, double? growthPercent, string? prediction,
        double? confidence, DateTime? lastUpdatedUtc)
    {
        var predDir = ParsePrediction(prediction);
        if (predDir == null) return Array.Empty<string>();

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
            var only = predDir switch
            {
                "Increasing" => "a possible increase",
                "Decreasing" => "a possible decrease",
                _ => "stable interest"
            };
            paragraphs.Add($"The AI model predicts {only} for {subject} over the next 7 days.");
        }

        if (confidence is double c)
        {
            var frac = c > 1.0 ? c / 100.0 : c;
            var pct = Math.Round(frac * 100.0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture);

            if (frac < LowConfidence)
                paragraphs.Add($"Confidence is {pct} out of 100, which is relatively low, so treat this prediction with caution.");
            else if (frac < HighConfidence)
                paragraphs.Add($"Confidence is {pct} out of 100, which is moderate.");
            else
                paragraphs.Add($"Confidence is {pct} out of 100, which is high.");
        }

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

    public sealed record Summary(string Headline, string Sentence, string Direction);

    public static Summary? Summarize(decimal? growthPercent, string? prediction, decimal? confidence)
        => Summarize((double?)growthPercent, prediction, (double?)confidence);

    public static Summary? Summarize(double? growthPercent, string? prediction, double? confidence)
    {
        var predDir = ParsePrediction(prediction);
        if (predDir == null) return null;

        var headline = predDir switch
        {
            "Increasing" => "Interest may rise in the next 7 days",
            "Decreasing" => "Interest may fall in the next 7 days",
            _ => "Interest may stay steady in the next 7 days"
        };
        var direction = predDir switch { "Increasing" => "up", "Decreasing" => "down", _ => "flat" };

        var future = predDir switch
        {
            "Increasing" => "a possible increase",
            "Decreasing" => "a possible decrease",
            _ => "steady interest"
        };

        string conf = "";
        if (confidence is double c)
        {
            var frac = c > 1.0 ? c / 100.0 : c;
            var word = frac < LowConfidence ? "low" : frac < HighConfidence ? "moderate" : "high";
            conf = $" with {word} confidence";
        }

        string sentence;
        if (growthPercent is double g)
        {
            var gd = g > FlatThresholdPercent ? Dir.Up
                   : g < -FlatThresholdPercent ? Dir.Down
                   : Dir.Flat;

            sentence = (gd, predDir) switch
            {
                (Dir.Up, "Increasing") => $"Interest has been growing, and the model expects it to keep growing{conf}.",
                (Dir.Down, "Decreasing") => $"Interest has been falling, and the model expects it to keep falling{conf}.",
                (Dir.Flat, "Stable") => $"Interest has been mostly flat, and the model expects it to stay that way{conf}.",
                (Dir.Down, _) => $"Despite a {Fmt(Math.Abs(g))}% decline in past interest, the model predicts {future}{conf}.",
                (Dir.Up, _) => $"Despite {Fmt(g)}% growth in past interest, the model predicts {future}{conf}.",
                _ => $"Interest has been mostly flat, but the model predicts {future}{conf}."
            };
        }
        else
        {
            sentence = $"The model predicts {future}{conf}.";
        }

        return new Summary(headline, sentence, direction);
    }

    private static string? ParsePrediction(string? p) => p?.Trim().ToLowerInvariant() switch
    {
        "increasing" => "Increasing",
        "stable" => "Stable",
        "decreasing" => "Decreasing",
        _ => null
    };

    private static string Fmt(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
}