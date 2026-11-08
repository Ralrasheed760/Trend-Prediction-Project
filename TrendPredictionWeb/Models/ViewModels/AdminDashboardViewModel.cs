namespace TrendPredictionWeb.Models.ViewModels;

public class AdminDashboardViewModel
{
    public string AdminName { get; set; } = "";
    public bool ServiceUnavailable { get; set; }

    public int UserCount { get; set; }
    public int ActiveUserCount { get; set; }
    public int SuspendedUserCount { get; set; }
    public int NewUsersThisWeek { get; set; }
    public int SourceCount { get; set; }
    public int ActiveSourceCount { get; set; }
    public int NotificationCount { get; set; }
    public int NotificationsLast24h { get; set; }
    public int TrendCount { get; set; }
    public int CategoryCount { get; set; }
    public int KeywordCount { get; set; }
    public int UserKeywordCount { get; set; }
    public int InactiveKeywordCount { get; set; }

    public List<AdminCategoryUsage> PopularCategories { get; set; } = new();
    public List<AdminTrendRow> TopTrends { get; set; } = new();
}

public class AdminCategoryUsage
{
    public string Name { get; set; } = "";
    public int Users { get; set; }
}

public class AdminTrendRow
{
    public int TrendId { get; set; }
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public double Score { get; set; }
    public string Prediction { get; set; } = "";
}