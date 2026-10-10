namespace TrendPredictionWeb.Models.ViewModels;

public class NotificationRow
{
    public int NotificationId { get; set; }
    public string? UserEmail { get; set; }
    public int TrendId { get; set; }
    public string Message { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public bool IsRead { get; set; }
}

public class NotificationListViewModel
{
    public List<NotificationRow> Items { get; set; } = new();
    public int Page { get; set; } = 1;
    public int TotalPages { get; set; } = 1;

    // للمستخدمة
    public bool UnreadOnly { get; set; }

    // للأدمن
    public string? Status { get; set; }
    public string? Search { get; set; }
}