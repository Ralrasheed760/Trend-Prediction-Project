using System.Net.Http.Json;
using System.Text.Json;
using TrendPredictionWeb.Models.FastApi;

namespace TrendPredictionWeb.Services;

// عميل خاص بـ Discovery: مهلته أطول من FastApiClient لأن الطلب يأخذ دقايق
public class DiscoveryClient
{
    private readonly HttpClient _http;
    private readonly ILogger<DiscoveryClient> _logger;

    public DiscoveryClient(HttpClient http, ILogger<DiscoveryClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    // نطلب من رزان اكتشاف وتحليل منتجات تصنيف واحد
    // ترجع null إذا فشل الاتصال أو رجع خطأ
    public async Task<DiscoveryAnalyzeDto?> AnalyzeCategoryAsync(
        int categoryId, int userId, int maxCandidates, int maxPipelineProducts,
        CancellationToken ct = default)
    {
        try
        {
            // execute_pipeline=true ضروري، بدونه يكون مجرد معاينة ولا يحفظ شيء
            var url = $"/discovery/analyze?category_id={categoryId}" +
                      $"&execute_pipeline=true&user_id={userId}" +
                      $"&max_candidates={maxCandidates}" +
                      $"&max_pipeline_products={maxPipelineProducts}";

            var response = await _http.PostAsync(url, null, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("FastAPI /discovery/analyze returned {Code} for category {CategoryId}",
                    (int)response.StatusCode, categoryId);
                return null;
            }

            return await response.Content.ReadFromJsonAsync<DiscoveryAnalyzeDto>(cancellationToken: ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // الموقع يتقفل: نوقف بدون ما نعتبره فشل
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(ex, "FastAPI /discovery/analyze failed for category {CategoryId}", categoryId);
            return null;
        }
    }
}