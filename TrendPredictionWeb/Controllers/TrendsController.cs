using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.FastApi;
using TrendPredictionWeb.Models.ViewModels;
using TrendPredictionWeb.Services;

namespace TrendPredictionWeb.Controllers;

[Authorize]
public class TrendsController : Controller
{
    private readonly TrendPredictionDbContext _db;
    private readonly FastApiClient _api;
    private readonly KeywordRegistrar _registrar;

    public TrendsController(TrendPredictionDbContext db, FastApiClient api, KeywordRegistrar registrar)
    {
        _db = db;
        _api = api;
        _registrar = registrar;
    }

    private static DateTime ToUtc(DateTime local) =>
        DateTime.SpecifyKind(local, DateTimeKind.Local).ToUniversalTime();

    [HttpGet]
    public async Task<IActionResult> Index(
        int? categoryId, string? keyword, string? prediction, string? sort,
        CancellationToken ct)
    {
        keyword = string.IsNullOrWhiteSpace(keyword) ? null : keyword.Trim();

        var categories = await _db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        var model = new TrendsIndexViewModel
        {
            Categories = categories,
            SelectedCategoryId = categoryId,
            Keyword = keyword,
            PredictionFilter = prediction
        };

        ViewBag.Sort = string.IsNullOrWhiteSpace(sort) ? "newest" : sort;

        // The categories are requested at the same time instead of one after another
        // (same requests and same result, less waiting when the page opens).
        var all = new List<TrendDto>();
        var results = await Task.WhenAll(
            categories.Select(c => _api.GetTrendsAsync(c.CategoryId, null, ct)));

        if (results.Any(r => r == null))
        {
            model.ServiceUnavailable = true;
        }
        else
        {
            foreach (var r in results)
                all.AddRange(r!.Trends);
        }

        if (!model.ServiceUnavailable)
        {
            if (keyword != null)
            {
                all = all.Where(t => t.Name != null &&
                        t.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            if (!string.IsNullOrWhiteSpace(prediction))
            {
                all = all.Where(t => string.Equals(t.Prediction, prediction,
                        StringComparison.OrdinalIgnoreCase))
                    .ToList();
            }

            ViewBag.CategoryCounts = all
                .GroupBy(t => t.CategoryId)
                .ToDictionary(g => g.Key, g => g.Count());
            ViewBag.TotalCount = all.Count;

            if (categoryId is int selected)
            {
                all = all.Where(t => t.CategoryId == selected).ToList();
            }

            var ids = all.Select(t => t.TrendId).ToList();
            var rawLast = await _db.TrendHistories
                .AsNoTracking()
                .Where(h => ids.Contains(h.TrendId))
                .GroupBy(h => h.TrendId)
                .Select(g => new { g.Key, Last = g.Max(h => h.RecordedAt) })
                .ToListAsync(ct);

            var lastUpdated = rawLast.ToDictionary(x => x.Key, x => (DateTime?)ToUtc(x.Last));
            ViewBag.LastUpdated = lastUpdated;

            var bookmarkedIds = new HashSet<int>();
            if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            {
                var saved = await _db.Bookmarks
                    .AsNoTracking()
                    .Where(b => b.UserId == userId && ids.Contains(b.TrendId))
                    .Select(b => b.TrendId)
                    .ToListAsync(ct);
                bookmarkedIds = saved.ToHashSet();
            }
            ViewBag.BookmarkedIds = bookmarkedIds;

            DateTime? Last(TrendDto t) =>
                lastUpdated.TryGetValue(t.TrendId, out var d) ? d : null;

            all = (string)ViewBag.Sort switch
            {
                "oldest" => all.OrderBy(t => Last(t) ?? DateTime.MaxValue).ToList(),
                "score" => all.OrderByDescending(t => t.TrendScore ?? 0).ToList(),
                _ => all.OrderByDescending(t => Last(t) ?? DateTime.MinValue).ToList()
            };

            model.Trends = all;
        }

        return View(model);
    }

    // Registration now returns immediately: the keyword is validated and saved, and the analysis
    // runs in the background (NewKeywordWorker). The page is not blocked while it is analyzed.
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Track(string? keyword, int? categoryId, CancellationToken ct)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
            return Unauthorized();

        var result = await _registrar.RegisterAsync(keyword, categoryId, userId, ct);

        return Json(new
        {
            ok = result.Status is RegisterStatus.Added or RegisterStatus.AlreadyTracked,
            status = result.Status.ToString(),
            message = result.Message,
            categoryId = result.CategoryId
        });
    }

    // Cheap check (database only, no call to the analysis service) that tells the page whether
    // the analysis of a keyword has finished: "processing" until its trend exists, then "ready".
    [HttpGet]
    public async Task<IActionResult> Status(int categoryId, string? keyword, CancellationToken ct)
    {
        keyword = keyword?.Trim();
        if (string.IsNullOrWhiteSpace(keyword)) return BadRequest();

        var ready = await _db.Trends
            .AsNoTracking()
            .AnyAsync(t => t.CategoryId == categoryId && t.Name == keyword, ct);

        return Json(new { state = ready ? "ready" : "processing" });
    }

    [HttpGet]
    public async Task<IActionResult> Shap(int id, CancellationToken ct)
    {
        var trend = await _db.Trends
            .AsNoTracking()
            .Where(t => t.TrendId == id)
            .Select(t => new { t.CategoryId, t.Name })
            .FirstOrDefaultAsync(ct);

        if (trend == null) return NotFound();

        var prediction = await _api.GetPredictionAsync(trend.CategoryId, trend.Name, ct);

        if (prediction is not { Status: "Predicted" })
        {
            return Json(new { available = false, items = Array.Empty<object>() });
        }

        var ft = prediction.Features;

        string ValueOf(string key) => ft == null ? "-" : key switch
        {
            "volume" => ft.Volume?.ToString("0.##") ?? "-",
            "growth" => ft.Growth is null ? "-" : ft.Growth.Value.ToString("+0.0;-0.0;0.0") + "%",
            "velocity" => ft.Velocity?.ToString("0.000") ?? "-",
            "engagement" => ft.Engagement?.ToString("0.00") ?? "-",
            "sentiment" => ft.Sentiment?.ToString("0.00") ?? "-",
            "relevance" => ft.Relevance?.ToString("0.00") ?? "-",
            "historical_behavior" => ft.HistoricalBehavior?.ToString("0.000") ?? "-",
            _ => "-"
        };

        var items = prediction.Explanation
            .Where(x => x.ShapValue != null)
            .OrderByDescending(x => Math.Abs(x.ShapValue!.Value))
            .Take(7)
            .Select(x => new { feature = x.Feature, shap = x.ShapValue, value = ValueOf(x.Feature) })
            .ToList();

        return Json(new { available = true, items });
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        var trend = await _db.Trends
            .AsNoTracking()
            .Include(t => t.Category)
            .FirstOrDefaultAsync(t => t.TrendId == id, ct);

        if (trend == null) return NotFound();

        var prediction = await _api.GetPredictionAsync(trend.CategoryId, trend.Name, ct);

        var evidence = await _db.TrendEvidences
            .AsNoTracking()
            .Include(e => e.DataSource)
            .Where(e => e.TrendId == id)
            .OrderByDescending(e => e.CheckedAt)
            .ToListAsync(ct);

        var history = await _db.TrendHistories
            .AsNoTracking()
            .Where(h => h.TrendId == id)
            .OrderByDescending(h => h.RecordedAt)
            .Take(30)
            .ToListAsync(ct);

        foreach (var h in history)
            h.RecordedAt = ToUtc(h.RecordedAt);

        var isBookmarked = false;
        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            isBookmarked = await _db.Bookmarks
                .AnyAsync(b => b.UserId == userId && b.TrendId == id, ct);
        }
        ViewBag.IsBookmarked = isBookmarked;

        var sentimentRows = await _db.TrendEvidences
            .AsNoTracking()
            .Where(e => e.TrendId == id
                        && e.ProcessedData != null
                        && e.ProcessedData.Sentiment != null)
            .GroupBy(e => e.ProcessedData!.Sentiment!.ToLower())
            .Select(g => new { Label = g.Key, Count = g.Count() })
            .ToListAsync(ct);

        int CountOf(string label) =>
            sentimentRows.Where(x => x.Label == label).Sum(x => x.Count);

        ViewBag.SentPositive = CountOf("positive");
        ViewBag.SentNeutral = CountOf("neutral");
        ViewBag.SentNegative = CountOf("negative");

        var model = new TrendDetailsViewModel
        {
            Trend = trend,
            Prediction = prediction is { Status: "Predicted" } ? prediction : null,
            Evidence = evidence,
            History = history,
            LastUpdated = history.Count > 0 ? history[0].RecordedAt : (DateTime?)null
        };

        return View(model);
    }
}