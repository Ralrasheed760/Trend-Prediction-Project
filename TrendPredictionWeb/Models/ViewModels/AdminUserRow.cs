namespace TrendPredictionWeb.Models.ViewModels;

public class AdminUserRow
{
    public int UserId { get; set; }
    public string FullName { get; set; } = "";
    public string Email { get; set; } = "";
    public string AccountStatus { get; set; } = "";
    public DateTime? CreatedAt { get; set; }
    public bool IsAdmin { get; set; }
}