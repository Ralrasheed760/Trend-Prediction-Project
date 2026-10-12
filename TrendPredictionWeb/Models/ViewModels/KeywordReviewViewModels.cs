using Microsoft.AspNetCore.Mvc.Rendering;

namespace TrendPredictionWeb.Models.ViewModels;

public class KeywordReviewRow
{
    public int KeywordId { get; set; }
    public string Keyword { get; set; } = "";
    public string CategoryName { get; set; } = "";
    public string CreatedBy { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string Status { get; set; } = "";
    public int UsedBy { get; set; }
}

public class KeywordReviewViewModel
{
    public List<KeywordReviewRow> Items { get; set; } = new();
    public List<SelectListItem> Categories { get; set; } = new();

    public int? CategoryId { get; set; }
    public string? Status { get; set; }
    public string? Search { get; set; }

    public int Page { get; set; } = 1;
    public int TotalPages { get; set; } = 1;

    public int TotalAll { get; set; }
    public int ActiveCount { get; set; }
    public int InactiveCount { get; set; }
}