using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrendPredictionWeb.Services;

public class KeywordValidationClient
{
    private readonly HttpClient _http;
    public KeywordValidationClient(HttpClient http) => _http = http;

    // يرجع درجة الارتباط، أو null إذا الخدمة مو متاحة
    public async Task<double?> GetScoreAsync(
        string keyword, string categoryName, string? description,
        IEnumerable<string> examples, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.PostAsJsonAsync("/validate", new
            {
                keyword,
                category_name = categoryName,
                category_description = description,
                examples
            }, ct);

            if (!response.IsSuccessStatusCode) return null;

            var result = await response.Content.ReadFromJsonAsync<ScoreResponse>(cancellationToken: ct);
            return result?.Score;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }

    private class ScoreResponse
    {
        [JsonPropertyName("score")]
        public double Score { get; set; }
    }
}