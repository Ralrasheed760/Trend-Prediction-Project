using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;
using TrendPredictionWeb.Services;

[Authorize(Roles = "Admin")]
public class AdminDashboardController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly FastApiClient _api;

    public AdminDashboardController(TrendPredictionDbContext db, FastApiClient api)
    {
        _db = db;
        _api = api;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var now = DateTime.Now;
        var weekAgo = now.AddDays(-7);
        var dayAgo = now.AddDays(-1);

        var userKeywords = _db.Keywords
            .AsNoTracking()
            .Where(k => k.KeywordType == "UserDefined");

        var model = new AdminDashboardViewModel
        {
            AdminName = User.Identity?.Name ?? "",
            UserCount = await _db.Users.CountAsync(ct),
            ActiveUserCount = await _db.Users.CountAsync(u => u.AccountStatus == "Active", ct),
            SuspendedUserCount = await _db.Users.CountAsync(u => u.AccountStatus == "Suspended" || u.AccountStatus == "Pending", ct),
            NewUsersThisWeek = await _db.Users.CountAsync(u => u.CreatedAt >= weekAgo, ct),
            SourceCount = await _db.DataSources.CountAsync(ct),
            ActiveSourceCount = await _db.DataSources.CountAsync(s => s.Status == "Active", ct),
            NotificationCount = await _db.Notifications.CountAsync(ct),
            NotificationsLast24h = await _db.Notifications.CountAsync(n => n.CreatedAt >= dayAgo, ct),
            TrendCount = await _db.Trends.CountAsync(ct),
            CategoryCount = await _db.Categories.CountAsync(ct),
            KeywordCount = await _db.Keywords.CountAsync(ct),
            UserKeywordCount = await userKeywords.CountAsync(ct),
            InactiveKeywordCount = await userKeywords.CountAsync(k => k.Status == "Inactive", ct)
        };

        model.PopularCategories = await _db.Preferences
            .AsNoTracking()
            .GroupBy(p => p.Category.Name)
            .Select(g => new AdminCategoryUsage { Name = g.Key, Users = g.Count() })
            .OrderByDescending(x => x.Users)
            .Take(5)
            .ToListAsync(ct);

        var categories = await _db.Categories
            .AsNoTracking()
            .Select(c => new { c.CategoryId, c.Name })
            .ToListAsync(ct);

        var allTrends = new List<AdminTrendRow>();

        foreach (var c in categories)
        {
            var result = await _api.GetTrendsAsync(c.CategoryId, null, ct);
            if (result == null)
            {
                model.ServiceUnavailable = true;
                break;
            }

            allTrends.AddRange(result.Trends.Select(t => new AdminTrendRow
            {
                TrendId = t.TrendId,
                Name = t.Name ?? "",
                Category = c.Name,
                Score = Math.Round((t.TrendScore ?? 0) * 100, 0),
                Prediction = t.Prediction ?? ""
            }));
        }

        model.TopTrends = allTrends
            .OrderByDescending(t => t.Score)
            .Take(5)
            .ToList();

        return View(model);
    }
}