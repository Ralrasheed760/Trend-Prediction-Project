using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TrendPredictionWeb.Services;

public class KeywordCategoryInfo
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public List<string> Examples { get; set; } = new();
}

public class KeywordCheckResult
{
    [JsonPropertyName("decision")] public string Decision { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("similarity")] public double Similarity { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";

    public bool IsAccepted => Decision == "accept";
}

public class KeywordValidationClient
{
    private readonly HttpClient _http;
    public KeywordValidationClient(HttpClient http) => _http = http;

    public async Task<KeywordCheckResult?> CheckAsync(
        string keyword, int selectedCategoryId,
        IEnumerable<KeywordCategoryInfo> categories, CancellationToken ct = default)
    {
        try
        {
            var body = new
            {
                keyword,
                selected_category_id = selectedCategoryId,
                categories = categories.Select(c => new
                {
                    category_id = c.Id,
                    name = c.Name,
                    description = c.Description,
                    examples = c.Examples
                }).ToList()
            };

            var response = await _http.PostAsJsonAsync("/validate", body, ct);
            if (!response.IsSuccessStatusCode) return null;

            return await response.Content.ReadFromJsonAsync<KeywordCheckResult>(cancellationToken: ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null;
        }
    }
}