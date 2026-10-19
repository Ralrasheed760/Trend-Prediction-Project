using System.Text.Json.Serialization;

namespace TrendPredictionWeb.Models.FastApi;

// الطلب اللي نرسله لرزان
public class ChatRequestDto
{
    [JsonPropertyName("category_id")]
    public int CategoryId { get; set; }

    [JsonPropertyName("keyword")]
    public string Keyword { get; set; } = "";

    [JsonPropertyName("question")]
    public string Question { get; set; } = "";
}

// الرد اللي يرجع من رزان
public class ChatResponseDto
{
    [JsonPropertyName("keyword")]
    public string? Keyword { get; set; }

    [JsonPropertyName("categoryId")]
    public int? CategoryId { get; set; }

    [JsonPropertyName("question")]
    public string? Question { get; set; }

    [JsonPropertyName("prediction")]
    public string? Prediction { get; set; }

    [JsonPropertyName("confidence")]
    public double? Confidence { get; set; }

    [JsonPropertyName("trendScore")]
    public double? TrendScore { get; set; }

    [JsonPropertyName("validationStatus")]
    public string? ValidationStatus { get; set; }

    [JsonPropertyName("chat")]
    public ChatResultDto? Chat { get; set; }
}

// الجزء اللي فيه جواب Gemini
public class ChatResultDto
{
    // Success / Unavailable / Error
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("answer")]
    public string? Answer { get; set; }

    [JsonPropertyName("message")]
    public string? Message { get; set; }
}