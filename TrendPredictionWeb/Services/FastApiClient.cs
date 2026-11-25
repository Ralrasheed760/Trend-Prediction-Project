using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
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

public class KeywordInfoDto
{
    [JsonPropertyName("keywordId")] public int KeywordId { get; set; }
    [JsonPropertyName("categoryId")] public int CategoryId { get; set; }
    [JsonPropertyName("keyword")] public string? Keyword { get; set; }
    [JsonPropertyName("keywordType")] public string? KeywordType { get; set; }
    [JsonPropertyName("createdByUserId")] public int? CreatedByUserId { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
}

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
    private static readonly Regex SecretInText = new(
        @"(?i)(api[_-]?key|apikey|key|token|secret)=([^&\s""']+)",
        RegexOptions.Compiled);

    private readonly HttpClient _http;
    private readonly ILogger<FastApiClient> _logger;

    // Quick read endpoints (trends, predict, chat) get their own, shorter timeout so that a busy
    // analysis service cannot freeze a web page for the full HttpClient timeout.
    // Long operations (refresh, create keyword) keep the HttpClient timeout (FastApi:TimeoutSeconds).
    private readonly TimeSpan _readTimeout;

    public FastApiClient(HttpClient http, ILogger<FastApiClient> logger, IConfiguration config)
    {
        _http = http;
        _logger = logger;
        _readTimeout = TimeSpan.FromSeconds(Math.Max(5, config.GetValue("FastApi:ReadTimeoutSeconds", 120)));
    }

    // ------------------------------------------------------------------
    // One place that sends a request and reads the answer, so every endpoint treats:
    //   success                         -> the parsed object
    //   HTTP error (4xx / 5xx)          -> null + log with the (redacted) server detail
    //   timeout                         -> null + log saying it timed out
    //   the caller cancelled (page closed / app stopping) -> OperationCanceledException (not a failure)
    // ------------------------------------------------------------------
    private async Task<T?> CallAsync<T>(
        string endpoint,
        string? keyword,
        Func<CancellationToken, Task<HttpResponseMessage>> send,
        CancellationToken ct,
        bool useReadTimeout) where T : class
    {
        CancellationTokenSource? timeoutCts = null;

        try
        {
            var token = ct;
            if (useReadTimeout)
            {
                timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeoutCts.CancelAfter(_readTimeout);
                token = timeoutCts.Token;
            }

            using var response = await send(token);

            if (!response.IsSuccessStatusCode)
            {
                var detail = await ReadDetailAsync(response, token);
                _logger.LogWarning("FastAPI {Endpoint} returned {Code} for keyword {Keyword}. Detail: {Detail}",
                    endpoint, (int)response.StatusCode, keyword ?? "-", detail);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<T>(cancellationToken: token);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException ex)
        {
            _logger.LogWarning(ex, "FastAPI {Endpoint} timed out for keyword {Keyword}", endpoint, keyword ?? "-");
            return null;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            _logger.LogWarning(ex, "FastAPI {Endpoint} failed for keyword {Keyword}", endpoint, keyword ?? "-");
            return null;
        }
        finally
        {
            timeoutCts?.Dispose();
        }
    }

    // Short server message for the log. Anything that looks like a key or token is hidden
    // so API keys never end up in the web application's logs.
    private static async Task<string> ReadDetailAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            body = SecretInText.Replace(body, "$1=***");
            return body.Length > 300 ? body[..300] : body;
        }
        catch
        {
            return "(no detail)";
        }
    }

    public Task<RefreshResult?> RefreshKeywordAsync(
        int categoryId, string keyword, CancellationToken ct = default) =>
        CallAsync<RefreshResult>(
            "/pipeline/refresh", keyword,
            t => _http.PostAsync(
                $"/pipeline/refresh?category_id={categoryId}&keyword={Uri.EscapeDataString(keyword)}", null, t),
            ct, useReadTimeout: false);

    public Task<KeywordCreateResult?> CreateKeywordAsync(
        int categoryId, string keyword, int userId, CancellationToken ct = default) =>
        CallAsync<KeywordCreateResult>(
            "/keywords", keyword,
            t => _http.PostAsync(
                $"/keywords?category_id={categoryId}&keyword={Uri.EscapeDataString(keyword)}&user_id={userId}", null, t),
            ct, useReadTimeout: false);

    public Task<TrendsResponse?> GetTrendsAsync(
        int categoryId, string? keyword = null, CancellationToken ct = default)
    {
        var url = $"/trends?category_id={categoryId}";
        if (!string.IsNullOrWhiteSpace(keyword))
            url += $"&keyword={Uri.EscapeDataString(keyword)}";

        return CallAsync<TrendsResponse>("/trends", keyword, t => _http.GetAsync(url, t), ct, useReadTimeout: true);
    }

    public Task<PredictDto?> GetPredictionAsync(
        int categoryId, string keyword, CancellationToken ct = default) =>
        CallAsync<PredictDto>(
            "/predict", keyword,
            t => _http.GetAsync(
                $"/predict?category_id={categoryId}&keyword={Uri.EscapeDataString(keyword)}", t),
            ct, useReadTimeout: true);

    public Task<ChatResponseDto?> AskAsync(
        int categoryId, string keyword, string question, CancellationToken ct = default)
    {
        var body = new ChatRequestDto
        {
            CategoryId = categoryId,
            Keyword = keyword,
            Question = question
        };

        return CallAsync<ChatResponseDto>(
            "/chat", keyword, t => _http.PostAsJsonAsync("/chat", body, t), ct, useReadTimeout: true);
    }
}