using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;

[Authorize(Roles = "Admin")]
public class AdminKeywordReviewController : Controller
{
    private const int PageSize = 20;
    private readonly TrendPredictionDbContext _db;

    public AdminKeywordReviewController(TrendPredictionDbContext db) => _db = db;

    public async Task<IActionResult> Index(int? categoryId, string? status, string? search, int page = 1)
    {
        var baseQuery = _db.Keywords.AsNoTracking().Where(k => k.KeywordType == "UserDefined");
        var query = baseQuery;

        if (categoryId.HasValue)
            query = query.Where(k => k.CategoryId == categoryId.Value);
        if (status == "Active" || status == "Inactive")
            query = query.Where(k => k.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            query = query.Where(k => k.Keyword1.Contains(search));
        }

        var total = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var keywords = await query
            .OrderByDescending(k => k.CreatedAt).ThenBy(k => k.Keyword1)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .ToListAsync();

        var categories = await _db.Categories.AsNoTracking().OrderBy(c => c.Name).ToListAsync();
        var catNames = categories.ToDictionary(c => c.CategoryId, c => c.Name);

        var userIds = keywords.Where(k => k.CreatedByUserId != null)
                              .Select(k => k.CreatedByUserId!.Value).Distinct().ToList();
        var emails = await _db.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.UserId))
            .ToDictionaryAsync(u => u.UserId, u => u.Email);

        // كم مستخدمة اختارت كل كلمة
        var ids = keywords.Select(k => k.KeywordId).ToList();
        var usage = (await _db.Preferences.AsNoTracking()
                .SelectMany(p => p.Keywords.Where(k => ids.Contains(k.KeywordId)).Select(k => k.KeywordId))
                .ToListAsync())
            .GroupBy(x => x).ToDictionary(g => g.Key, g => g.Count());

        var vm = new KeywordReviewViewModel
        {
            CategoryId = categoryId,
            Status = status,
            Search = search,
            Page = page,
            TotalPages = totalPages,
            TotalAll = await baseQuery.CountAsync(),
            ActiveCount = await baseQuery.CountAsync(k => k.Status == "Active"),
            InactiveCount = await baseQuery.CountAsync(k => k.Status == "Inactive"),
            Categories = categories
                .Select(c => new SelectListItem(c.Name, c.CategoryId.ToString(), c.CategoryId == categoryId))
                .ToList(),
            Items = keywords.Select(k => new KeywordReviewRow
            {
                KeywordId = k.KeywordId,
                Keyword = k.Keyword1,
                CategoryName = catNames.GetValueOrDefault(k.CategoryId, "?"),
                CreatedBy = k.CreatedByUserId.HasValue
                    ? emails.GetValueOrDefault(k.CreatedByUserId.Value, "(deleted user)")
                    : "-",
                CreatedAt = k.CreatedAt,
                Status = k.Status,
                UsedBy = usage.GetValueOrDefault(k.KeywordId, 0)
            }).ToList()
        };

        return View(vm);
    }

    // تعطيل أو تفعيل الكلمة
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleStatus(int id, int? categoryId, string? status, string? search, int page = 1)
    {
        var k = await _db.Keywords.FirstOrDefaultAsync(x => x.KeywordId == id && x.KeywordType == "UserDefined");
        if (k == null) return NotFound();

        k.Status = k.Status == "Active" ? "Inactive" : "Active";
        await _db.SaveChangesAsync();

        TempData["Success"] = $"\"{k.Keyword1}\" is now {k.Status}.";
        return Back(categoryId, status, search, page);
    }

    // حذف نهائي للكلمة
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, int? categoryId, string? status, string? search, int page = 1)
    {
        var k = await _db.Keywords.FirstOrDefaultAsync(x => x.KeywordId == id && x.KeywordType == "UserDefined");
        if (k == null) return NotFound();

        try
        {
            var prefs = await _db.Preferences.Include(p => p.Keywords)
                .Where(p => p.Keywords.Any(x => x.KeywordId == id)).ToListAsync();
            foreach (var p in prefs)
                p.Keywords.Remove(p.Keywords.First(x => x.KeywordId == id));

            _db.Keywords.Remove(k);
            await _db.SaveChangesAsync();
            TempData["Success"] = $"\"{k.Keyword1}\" deleted.";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "This keyword is linked to other data and cannot be deleted. Deactivate it instead.";
        }

        return Back(categoryId, status, search, page);
    }

    private IActionResult Back(int? categoryId, string? status, string? search, int page)
        => RedirectToAction(nameof(Index), new { categoryId, status, search, page });
}