using TrendPredictionWeb.Models.FastApi;

namespace TrendPredictionWeb.Models.ViewModels;

public class DashboardViewModel
{
    public string UserName { get; set; } = "";
    public bool ServiceUnavailable { get; set; }
    public DateTime? LastVisit { get; set; }
    public string MySummary { get; set; } = "";
    public string OthersSummary { get; set; } = "";
    public string TopSummary { get; set; } = "";

    // Short summary data (names only) for the three boxes at the top of the dashboard
    public List<string> MyRising { get; set; } = new();
    public List<string> MyStable { get; set; } = new();
    public List<string> MyFalling { get; set; } = new();
    public List<string> OthersRising { get; set; } = new();
    public List<string> OthersFalling { get; set; } = new();
    public string TopName { get; set; } = "";
    public string TopCategory { get; set; } = "";
    public string TopStrength { get; set; } = "";

    public List<DashboardCategory> Categories { get; set; } = new();

    public int MatchingCount => Categories.Sum(c => c.Trends.Count);
}

public class DashboardCategory
{
    public int CategoryId { get; set; }
    public string Name { get; set; } = "";
    public bool HasPicks { get; set; }
    public List<TrendDto> Trends { get; set; } = new();
    public List<CompareItem> Compare { get; set; } = new();
}

public class CompareItem
{
    public int TrendId { get; set; }
    public string Name { get; set; } = "";
    public double Score { get; set; }
    public bool IsMine { get; set; }
}