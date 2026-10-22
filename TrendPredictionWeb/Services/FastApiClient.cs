using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using TrendPredictionWeb.Models.FastApi;

namespace TrendPredictionWeb.Services;

public class RefreshResult
{
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("keyword")] public string? Keyword { get; set; }
    [JsonPropertyName("trend_id")] public int? TrendId { get; set; }
    [JsonPropertyName("collection_status")] public string? CollectionStatus { get; set; }
    [JsonPropertyName("failed_sources")] public List<string>? FailedSources { get; set; }

    public bool IsCompleted => Status == "Completed";
    public bool IsPartial => IsCompleted && CollectionStatus == "PartialError";
}

// معلومات الكلمة اللي ترجع من POST /keywords
public class KeywordInfoDto
{
    [JsonPropertyName("keywordId")] public int KeywordId { get; set; }
    [JsonPropertyName("categoryId")] public int CategoryId { get; set; }
    [JsonPropertyName("keyword")] public string? Keyword { get; set; }
    [JsonPropertyName("keywordType")] public string? KeywordType { get; set; }
    [JsonPropertyName("createdByUserId")] public int? CreatedByUserId { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
}

// رد POST /keywords: Created (جديدة وتم تحليلها) أو Existing (موجودة من قبل)
public class KeywordCreateResult
{
    [JsonPropertyName("status")] public string Status { get; set; } = "";
    [JsonPropertyName("keyword")] public KeywordInfoDto? Keyword { get; set; }
    [JsonPropertyName("pipelineExecuted")] public bool PipelineExecuted { get; set; }
    [JsonPropertyName("pipelineSucceeded")] public bool? PipelineSucceeded { get; set; }
    [JsonPropertyName("pipeline")] public RefreshResult? Pipeline { get; set; }

    public bool IsCreated => Status == "Created";
    public bool IsExisting => Status == "Existing";
}

public class FastApiClient
{
    private readonly HttpClient _http;
    private readonly ILogger<FastApiClient> _logger;

    public FastApiClient(HttpClient http, ILogger<FastApiClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<RefreshResult?> RefreshKeywordAsync(
        int categoryId, string keyword, CancellationToken ct = default)
    {
        try
        {
            var url = $"/pipeline/refresh?category_id={categoryId}&keyword={Uri.EscapeDataString(keyword)}";
            var response = await _http.PostAsync(url, null, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("FastAPI returned {Code} for keyword {Keyword}",
                    (int)response.StatusCode, keyword);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<RefreshResult>(cancellationToken: ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "FastAPI refresh failed for keyword {Keyword}", keyword);
            return null;
        }
    }

    // ننشئ كلمة جديدة ونحللها في طلب واحد (رزان تحفظها وتشغّل التحليل)
    public async Task<KeywordCreateResult?> CreateKeywordAsync(
        int categoryId, string keyword, int userId, CancellationToken ct = default)
    {
        try
        {
            var url = $"/keywords?category_id={categoryId}&keyword={Uri.EscapeDataString(keyword)}&user_id={userId}";
            var response = await _http.PostAsync(url, null, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("FastAPI /keywords returned {Code} for keyword {Keyword}",
                    (int)response.StatusCode, keyword);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<KeywordCreateResult>(cancellationToken: ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "FastAPI /keywords failed for keyword {Keyword}", keyword);
            return null;
        }
    }

    public async Task<TrendsResponse?> GetTrendsAsync(
        int categoryId, string? keyword = null, CancellationToken ct = default)
    {
        try
        {
            var url = $"/trends?category_id={categoryId}";
            if (!string.IsNullOrWhiteSpace(keyword))
                url += $"&keyword={Uri.EscapeDataString(keyword)}";

            var response = await _http.GetAsync(url, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("FastAPI /trends returned {Code}", (int)response.StatusCode);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<TrendsResponse>(cancellationToken: ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "FastAPI /trends failed");
            return null;
        }
    }

    // التنبؤ + الخصائص + SHAP لترند واحد
    public async Task<PredictDto?> GetPredictionAsync(
        int categoryId, string keyword, CancellationToken ct = default)
    {
        try
        {
            var url = $"/predict?category_id={categoryId}&keyword={Uri.EscapeDataString(keyword)}";
            var response = await _http.GetAsync(url, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("FastAPI /predict returned {Code} for keyword {Keyword}",
                    (int)response.StatusCode, keyword);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<PredictDto>(cancellationToken: ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "FastAPI /predict failed for keyword {Keyword}", keyword);
            return null;
        }
    }

    // نسأل المساعد (Gemini) عن ترند عبر خدمة رزان
    public async Task<ChatResponseDto?> AskAsync(
        int categoryId, string keyword, string question, CancellationToken ct = default)
    {
        try
        {
            var body = new ChatRequestDto
            {
                CategoryId = categoryId,
                Keyword = keyword,
                Question = question
            };

            var response = await _http.PostAsJsonAsync("/chat", body, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("FastAPI /chat returned {Code} for keyword {Keyword}",
                    (int)response.StatusCode, keyword);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<ChatResponseDto>(cancellationToken: ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "FastAPI /chat failed for keyword {Keyword}", keyword);
            return null;
        }
    }
}