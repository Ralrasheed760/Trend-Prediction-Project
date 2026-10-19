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

    public TrendsController(TrendPredictionDbContext db, FastApiClient api)
    {
        _db = db;
        _api = api;
    }

    [HttpGet]
    public async Task<IActionResult> Index(
        int? categoryId, string? keyword, string? prediction, string? sort,
        CancellationToken ct)
    {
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

        // 1) نجيب ترندات كل الفئات من رزان (دايمًا)
        var all = new List<TrendDto>();
        foreach (var c in categories)
        {
            var result = await _api.GetTrendsAsync(c.CategoryId, null, ct);
            if (result == null)
            {
                model.ServiceUnavailable = true;
                break;
            }
            all.AddRange(result.Trends);
        }

        if (!model.ServiceUnavailable)
        {
            // 2) فلتر البحث وفلتر التوقع (يشمل كل الفئات)
            if (!string.IsNullOrWhiteSpace(keyword))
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

            // 3) عدد الترندات لكل فئة: بعد البحث والتوقع، وقبل فلتر الفئة
            ViewBag.CategoryCounts = all
                .GroupBy(t => t.CategoryId)
                .ToDictionary(g => g.Key, g => g.Count());
            ViewBag.TotalCount = all.Count;

            // 4) فلتر الفئة المختارة
            if (categoryId is int selected)
            {
                all = all.Where(t => t.CategoryId == selected).ToList();
            }

            // 5) آخر تحديث لكل ترند (من TrendHistory)
            var ids = all.Select(t => t.TrendId).ToList();
            var lastUpdated = await _db.TrendHistories
                .AsNoTracking()
                .Where(h => ids.Contains(h.TrendId))
                .GroupBy(h => h.TrendId)
                .Select(g => new { g.Key, Last = g.Max(h => h.RecordedAt) })
                .ToDictionaryAsync(x => x.Key, x => (DateTime?)x.Last, ct);

            ViewBag.LastUpdated = lastUpdated;

            // 6) أي ترندات من هذي حافظتها المستخدمة الحالية (للنجمة)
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

            // 7) الترتيب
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

    // تستخدمها اللوحة الجانبية في Trends لجلب الخصائص (SHAP) في الخلفية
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

        // لو رزان واقفة أو ما فيه توقع تفصيلي
        if (prediction is not { Status: "Predicted" })
        {
            return Json(new { available = false, items = Array.Empty<object>() });
        }

        // أهم 7 خصائص حسب قوة التأثير (بغض النظر عن الإشارة)
        var items = prediction.Explanation
            .Where(x => x.ShapValue != null)
            .OrderByDescending(x => Math.Abs(x.ShapValue!.Value))
            .Take(7)
            .Select(x => new { feature = x.Feature, shap = x.ShapValue })
            .ToList();

        return Json(new { available = true, items });
    }

    [HttpGet]
    public async Task<IActionResult> Details(int id, CancellationToken ct)
    {
        // 1) الترند من القاعدة
        var trend = await _db.Trends
            .AsNoTracking()
            .Include(t => t.Category)
            .FirstOrDefaultAsync(t => t.TrendId == id, ct);

        if (trend == null) return NotFound();

        // 2) التوقع والخصائص وSHAP من رزان
        var prediction = await _api.GetPredictionAsync(trend.CategoryId, trend.Name, ct);

        // 3) الأدلة والتاريخ من القاعدة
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

        // 4) هل المستخدمة الحالية حافظة هذا الترند؟
        var isBookmarked = false;
        if (int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            isBookmarked = await _db.Bookmarks
                .AnyAsync(b => b.UserId == userId && b.TrendId == id, ct);
        }
        ViewBag.IsBookmarked = isBookmarked;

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