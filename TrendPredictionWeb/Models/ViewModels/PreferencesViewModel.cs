using System.ComponentModel.DataAnnotations;

namespace TrendPredictionWeb.Models.ViewModels;

public class PreferencesViewModel
{
    public List<CategoryOption> Categories { get; set; } = new();
}

public class CategoryOption
{
    public int CategoryId { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public bool Selected { get; set; }

    public string? KeywordsText { get; set; }

    public List<string> Suggestions { get; set; } = new();
}