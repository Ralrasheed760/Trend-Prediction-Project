using System.Text.Json.Serialization;

namespace TrendPredictionWeb.Models.FastApi;

// نتيجة منتج واحد داخل نتيجة التصنيف
public class DiscoveryProductResultDto
{
    [JsonPropertyName("keyword")] public string? Keyword { get; set; }
    [JsonPropertyName("categoryId")] public int? CategoryId { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("trendId")] public int? TrendId { get; set; }
    [JsonPropertyName("prediction")] public string? Prediction { get; set; }
    [JsonPropertyName("confidence")] public double? Confidence { get; set; }
    [JsonPropertyName("trendScore")] public double? TrendScore { get; set; }
    [JsonPropertyName("validationStatus")] public string? ValidationStatus { get; set; }
    [JsonPropertyName("historySaved")] public bool? HistorySaved { get; set; }
    [JsonPropertyName("message")] public string? Message { get; set; }
}

// رد /discovery/analyze لتصنيف واحد
public class DiscoveryAnalyzeDto
{
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("message")] public string? Message { get; set; }
    [JsonPropertyName("categoryId")] public int? CategoryId { get; set; }
    [JsonPropertyName("totalCandidates")] public int TotalCandidates { get; set; }
    [JsonPropertyName("qualifiedCandidates")] public int QualifiedCandidates { get; set; }
    [JsonPropertyName("selectedProducts")] public int SelectedProducts { get; set; }
    [JsonPropertyName("completedProducts")] public int CompletedProducts { get; set; }
    [JsonPropertyName("existingProducts")] public int ExistingProducts { get; set; }
    [JsonPropertyName("failedProducts")] public int FailedProducts { get; set; }
    [JsonPropertyName("results")] public List<DiscoveryProductResultDto> Results { get; set; } = new();

    // الحالات اللي تعتبر "اشتغل بدون مشكلة"
    public bool IsOk => Status is "Completed" or "PartialSuccess" or "NoQualifiedProducts";

    // رزان تقول: في طلب Discovery ثاني شغال الحين
    public bool IsAlreadyRunning => Status == "AlreadyRunning";
}