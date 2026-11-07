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

// [Amshaa] Added: one category in the validation response, with its similarity to the keyword.
// Used to auto-detect the best category when the user does not pick one.
public class KeywordCategoryScore
{
    [JsonPropertyName("category_id")] public int CategoryId { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("similarity")] public double Similarity { get; set; }
}

public class KeywordCheckResult
{
    [JsonPropertyName("decision")] public string Decision { get; set; } = "";
    [JsonPropertyName("reason")] public string Reason { get; set; } = "";
    [JsonPropertyName("similarity")] public double Similarity { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";

    // [Amshaa] Added: all categories sorted from best match to worst.
    [JsonPropertyName("scores")] public List<KeywordCategoryScore> Scores { get; set; } = new();

    public bool IsAccepted => Decision == "accept";

    // [Amshaa] Added: the best matching category (first item in Scores), or null if the list is empty.
    // The keyword is saved under this category when the user did not choose one.
    public int? BestCategoryId => Scores.Count > 0 ? Scores[0].CategoryId : null;

    // [Amshaa] Added: true for rejections that do not depend on the chosen category
    // (spelling, out of scope, invalid). Retrying with another category would not help,
    // so the keyword is rejected immediately.
    public bool IsCategoryIndependentRejection =>
        Reason is "spelling" or "out_of_scope" or "invalid";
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