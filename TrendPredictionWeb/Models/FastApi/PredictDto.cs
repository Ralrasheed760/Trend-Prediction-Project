using System.Text.Json.Serialization;

namespace TrendPredictionWeb.Models.FastApi;

public class PredictDto
{
    [JsonPropertyName("trend_id")] public int? TrendId { get; set; }
    [JsonPropertyName("keyword")] public string? Keyword { get; set; }
    [JsonPropertyName("category_id")] public int CategoryId { get; set; }
    [JsonPropertyName("prediction")] public string? Prediction { get; set; }
    [JsonPropertyName("confidence")] public double? Confidence { get; set; }
    [JsonPropertyName("features")] public FeaturesDto? Features { get; set; }
    [JsonPropertyName("explanation")] public List<ShapItemDto> Explanation { get; set; } = new();
    [JsonPropertyName("status")] public string? Status { get; set; }
}

public class FeaturesDto
{
    [JsonPropertyName("volume")] public double? Volume { get; set; }
    [JsonPropertyName("growth")] public double? Growth { get; set; }
    [JsonPropertyName("velocity")] public double? Velocity { get; set; }
    [JsonPropertyName("engagement")] public double? Engagement { get; set; }
    [JsonPropertyName("sentiment")] public double? Sentiment { get; set; }
    [JsonPropertyName("relevance")] public double? Relevance { get; set; }
    [JsonPropertyName("historical_behavior")] public double? HistoricalBehavior { get; set; }
}

public class ShapItemDto
{
    [JsonPropertyName("feature")] public string Feature { get; set; } = "";
    [JsonPropertyName("value")] public double? Value { get; set; }
    [JsonPropertyName("shap_value")] public double? ShapValue { get; set; }
}