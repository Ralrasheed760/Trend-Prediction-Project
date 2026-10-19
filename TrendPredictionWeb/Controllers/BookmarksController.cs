using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Controllers;

[Authorize]
public class BookmarksController : Controller
{
    private readonly TrendPredictionDbContext _db;

    public BookmarksController(TrendPredictionDbContext db)
    {
        _db = db;
    }

    // رقم المستخدمة الحالية من الجلسة
    private int? CurrentUserId =>
        int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    // قائمة المحفوظات
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Challenge();

        var items = await _db.Bookmarks
            .AsNoTracking()
            .Include(b => b.Trend).ThenInclude(t => t.Category)
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.SavedDate)
            .ToListAsync(ct);

        return View(items);
    }

    // حفظ ترند
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Add(int trendId, string? returnUrl, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Challenge();

        var trendExists = await _db.Trends.AnyAsync(t => t.TrendId == trendId, ct);
        if (!trendExists) return NotFound();

        var already = await _db.Bookmarks
            .AnyAsync(b => b.UserId == userId && b.TrendId == trendId, ct);

        if (!already)
        {
            _db.Bookmarks.Add(new Bookmark
            {
                UserId = userId,
                TrendId = trendId,
                SavedDate = DateTime.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }

        TempData["Message"] = already
            ? "This trend is already in your bookmarks."
            : "Trend saved to your bookmarks.";

        return RedirectBack(returnUrl);
    }

    // إزالة الحفظ (نحذف الحفظ فقط، مو الترند)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Remove(int trendId, string? returnUrl, CancellationToken ct)
    {
        if (CurrentUserId is not int userId) return Challenge();

        var bookmark = await _db.Bookmarks
            .FirstOrDefaultAsync(b => b.UserId == userId && b.TrendId == trendId, ct);

        if (bookmark != null)
        {
            _db.Bookmarks.Remove(bookmark);
            await _db.SaveChangesAsync(ct);
            TempData["Message"] = "Bookmark removed.";
        }

        return RedirectBack(returnUrl);
    }

    // نرجع للصفحة اللي جينا منها (بشرط تكون من موقعنا)
    private IActionResult RedirectBack(string? returnUrl) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction(nameof(Index));
}