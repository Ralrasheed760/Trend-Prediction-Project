using TrendPredictionWeb.Models.FastApi;

namespace TrendPredictionWeb.Models.ViewModels;

public class TrendDetailsViewModel
{
    public Trend Trend { get; set; } = null!;

    // من خدمة رزان (null لو الخدمة ما ردت)
    public PredictDto? Prediction { get; set; }

    public List<TrendEvidence> Evidence { get; set; } = new();
    public List<TrendHistory> History { get; set; } = new();
    public DateTime? LastUpdated { get; set; }
}