using System.Text.Json.Serialization;

namespace TrendPredictionWeb.Models.FastApi;

public class TrendDto
{
    [JsonPropertyName("trendId")] public int TrendId { get; set; }
    [JsonPropertyName("categoryId")] public int CategoryId { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("description")] public string? Description { get; set; }
    [JsonPropertyName("growthRate")] public double? GrowthRate { get; set; }
    [JsonPropertyName("sentimentScore")] public double? SentimentScore { get; set; }
    [JsonPropertyName("confidenceScore")] public double? ConfidenceScore { get; set; }
    [JsonPropertyName("validationStatus")] public string? ValidationStatus { get; set; }
    [JsonPropertyName("trendScore")] public double? TrendScore { get; set; }
    [JsonPropertyName("prediction")] public string? Prediction { get; set; }
}

public class TrendsResponse
{
    [JsonPropertyName("categoryId")] public int CategoryId { get; set; }
    [JsonPropertyName("keyword")] public string? Keyword { get; set; }
    [JsonPropertyName("count")] public int Count { get; set; }
    [JsonPropertyName("trends")] public List<TrendDto> Trends { get; set; } = new();
}