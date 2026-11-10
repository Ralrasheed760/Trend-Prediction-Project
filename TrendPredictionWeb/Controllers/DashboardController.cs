using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.FastApi;
using TrendPredictionWeb.Models.ViewModels;
using TrendPredictionWeb.Services;

[Authorize]
public class DashboardController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly FastApiClient _api;

    public DashboardController(TrendPredictionDbContext db, FastApiClient api)
    {
        _db = db;
        _api = api;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (User.IsInRole("Admin"))
            return RedirectToAction("Index", "AdminDashboard");

        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        var model = new DashboardViewModel
        {
            UserName = User.Identity?.Name ?? "",
            LastVisit = await GetLastVisitAsync(userId, ct)
        };

        var prefCategories = await _db.Preferences
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => new
            {
                p.CategoryId,
                p.Category.Name,
                Keywords = p.Keywords.Select(k => k.Keyword1).ToList()
            })
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        var others = new List<TrendDto>();
        var fetched = new Dictionary<int, List<TrendDto>>();

        foreach (var c in prefCategories)
        {
            var result = await _api.GetTrendsAsync(c.CategoryId, null, ct);
            if (result == null)
            {
                model.ServiceUnavailable = true;
                break;
            }

            var hasPicks = c.Keywords.Count > 0;

            var all = result.Trends
                .OrderByDescending(t => t.TrendScore ?? 0)
                .ToList();

            fetched[c.CategoryId] = all;

            var picked = hasPicks
                ? all.Where(t => t.Name != null &&
                    c.Keywords.Contains(t.Name, StringComparer.OrdinalIgnoreCase)).ToList()
                : new List<TrendDto>();

            var pickedIds = picked.Select(t => t.TrendId).ToHashSet();
            others.AddRange(all.Where(t => !pickedIds.Contains(t.TrendId)));

            model.Categories.Add(new DashboardCategory
            {
                CategoryId = c.CategoryId,
                Name = c.Name,
                HasPicks = hasPicks,
                Trends = hasPicks ? picked : all.Take(5).ToList(),
                Compare = BuildCompare(picked, all, hasPicks)
            });
        }

        (TrendDto Trend, int CategoryId, string Category)? globalBest = null;

        if (!model.ServiceUnavailable)
        {
            var categoryList = await _db.Categories
                .AsNoTracking()
                .Select(c => new { c.CategoryId, c.Name })
                .ToListAsync(ct);

            foreach (var cat in categoryList)
            {
                if (!fetched.TryGetValue(cat.CategoryId, out var list))
                {
                    var res = await _api.GetTrendsAsync(cat.CategoryId, null, ct);
                    if (res == null) continue;
                    list = res.Trends.ToList();
                }

                var top = list
                    .OrderByDescending(t => t.TrendScore ?? 0)
                    .FirstOrDefault();

                if (top != null &&
                    (globalBest == null || (top.TrendScore ?? 0) > (globalBest.Value.Trend.TrendScore ?? 0)))
                {
                    globalBest = (top, cat.CategoryId, cat.Name);
                }
            }
        }

        var myCategoryIds = prefCategories.Select(c => c.CategoryId).ToHashSet();

        BuildSummaries(model, others, globalBest, myCategoryIds);

        return View(model);
    }

    private static List<CompareItem> BuildCompare(List<TrendDto> mine, List<TrendDto> categoryTrends, bool hasPicks)
    {
        if (!hasPicks)
        {
            return categoryTrends
                .OrderByDescending(t => t.TrendScore ?? 0)
                .Take(5)
                .Select(t => new CompareItem
                {
                    TrendId = t.TrendId,
                    Name = t.Name ?? "",
                    Score = Math.Round((t.TrendScore ?? 0) * 100, 0),
                    IsMine = false
                })
                .ToList();
        }

        if (mine.Count == 0) return new List<CompareItem>();

        var mineIds = mine.Select(t => t.TrendId).ToHashSet();

        var picks = mine
            .OrderByDescending(t => t.TrendScore ?? 0)
            .Take(5)
            .ToList();

        var fillers = categoryTrends
            .Where(t => !mineIds.Contains(t.TrendId))
            .OrderByDescending(t => t.TrendScore ?? 0)
            .Take(5 - picks.Count)
            .ToList();

        return picks
            .Concat(fillers)
            .OrderByDescending(t => t.TrendScore ?? 0)
            .Select(t => new CompareItem
            {
                TrendId = t.TrendId,
                Name = t.Name ?? "",
                Score = Math.Round((t.TrendScore ?? 0) * 100, 0),
                IsMine = mineIds.Contains(t.TrendId)
            })
            .ToList();
    }

    private static bool Is(TrendDto t, string prediction) =>
        string.Equals(t.Prediction, prediction, StringComparison.OrdinalIgnoreCase);

    private static string Strength(TrendDto t) =>
        ((t.TrendScore ?? 0) * 100).ToString("0");

    private static string Names(IEnumerable<TrendDto> trends)
    {
        var list = trends.Select(t => t.Name).ToList();
        return list.Count switch
        {
            0 => "",
            1 => list[0],
            _ => string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1]
        };
    }

    private static string Verb(int count, string one, string many) =>
        count == 1 ? one : many;

    private static void BuildSummaries(
        DashboardViewModel model,
        List<TrendDto> others,
        (TrendDto Trend, int CategoryId, string Category)? globalBest,
        HashSet<int> myCategoryIds)
    {
        var mine = model.Categories
            .Where(c => c.HasPicks)
            .SelectMany(c => c.Trends)
            .OrderByDescending(t => t.TrendScore ?? 0)
            .ToList();

        if (mine.Count == 0)
        {
            model.MySummary = "You have no matching trends yet. Pick some keywords in your preferences.";
        }
        else
        {
            var first = mine[0];
            var text = $"{first.Name} is your strongest pick (Trend Strength {Strength(first)}/100).";

            var rising = mine.Skip(1).Where(t => Is(t, "Increasing")).Take(2).ToList();
            if (rising.Count > 0)
                text += $" {Names(rising)} {Verb(rising.Count, "is", "are")} also rising.";

            var falling = mine.Where(t => Is(t, "Decreasing")).Take(2).ToList();
            if (falling.Count > 0)
                text += $" {Names(falling)} {Verb(falling.Count, "is", "are")} losing interest.";

            model.MySummary = text;
        }

        if (others.Count == 0)
        {
            model.OthersSummary = "There are no other trends to show in your categories right now.";
        }
        else
        {
            var strong = others
                .OrderByDescending(t => t.TrendScore ?? 0)
                .Take(2)
                .ToList();
            var text = $"{Names(strong)} {Verb(strong.Count, "is", "are")} getting strong attention in your categories.";

            var cooling = others
                .Where(t => Is(t, "Decreasing"))
                .OrderBy(t => t.GrowthRate ?? 0)
                .Take(1)
                .ToList();
            if (cooling.Count > 0)
                text += $" {Names(cooling)} is cooling down.";

            model.OthersSummary = text;
        }

        if (globalBest == null)
        {
            model.TopSummary = "No trends to rank yet.";
        }
        else
        {
            var best = globalBest.Value.Trend;
            var category = globalBest.Value.Category;

            var text = $"{best.Name} in {category} is the strongest trend across all categories right now (Trend Strength {Strength(best)}/100).";

            if (mine.Any(t => t.TrendId == best.TrendId))
                text += " It is one of your picks.";
            else if (myCategoryIds.Contains(globalBest.Value.CategoryId))
                text += " It is in one of your categories.";
            else
                text += " It is outside your categories.";

            model.TopSummary = text;
        }

        // ---- Short summary for the three boxes (names only) ----
        List<string> NamesOf(IEnumerable<TrendDto> list) =>
            list.Select(t => t.Name ?? "").ToList();

        model.MyRising = NamesOf(mine.Where(t => Is(t, "Increasing")));
        model.MyStable = NamesOf(mine.Where(t => Is(t, "Stable")));
        model.MyFalling = NamesOf(mine.Where(t => Is(t, "Decreasing")));

        model.OthersRising = NamesOf(others.Where(t => Is(t, "Increasing"))
                                           .OrderByDescending(t => t.TrendScore ?? 0).Take(2));
        model.OthersFalling = NamesOf(others.Where(t => Is(t, "Decreasing"))
                                            .OrderBy(t => t.GrowthRate ?? 0).Take(1));

        if (globalBest != null)
        {
            model.TopName = globalBest.Value.Trend.Name ?? "";
            model.TopCategory = globalBest.Value.Category;
            model.TopStrength = Strength(globalBest.Value.Trend);
        }
    }

    private async Task<DateTime?> GetLastVisitAsync(int userId, CancellationToken ct)
    {
        var cookieName = $"tp_prev_visit_{userId}";

        if (Request.Cookies.TryGetValue(cookieName, out var saved) &&
            long.TryParse(saved, out var ticks))
        {
            return ticks > 0 ? new DateTime(ticks) : null;
        }

        var stored = await _db.Database
            .SqlQuery<DateTime?>($"SELECT lastVisitAt AS Value FROM [dbo].[User] WHERE userId = {userId}")
            .ToListAsync(ct);
        var previous = stored.FirstOrDefault();

        var now = DateTime.Now;
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [dbo].[User] SET lastVisitAt = {now} WHERE userId = {userId}", ct);

        Response.Cookies.Append(cookieName, (previous?.Ticks ?? 0).ToString(),
            new CookieOptions { HttpOnly = true });

        return previous;
    }
}