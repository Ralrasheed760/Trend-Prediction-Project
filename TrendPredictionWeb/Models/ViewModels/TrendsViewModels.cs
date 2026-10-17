using TrendPredictionWeb.Models.FastApi;

namespace TrendPredictionWeb.Models.ViewModels;

public class TrendsIndexViewModel
{
    public List<Category> Categories { get; set; } = new();
    public int? SelectedCategoryId { get; set; }
    public string? Keyword { get; set; }
    public string? PredictionFilter { get; set; }
    public List<TrendDto> Trends { get; set; } = new();
    public bool ServiceUnavailable { get; set; }
}