using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;

[Authorize]
public class NotificationsController : Controller
{
    private const int PageSize = 15;
    private readonly TrendPredictionDbContext _db;
    public NotificationsController(TrendPredictionDbContext db) => _db = db;

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    // 6.7 view/read request -> notification list
    public async Task<IActionResult> Index(bool unreadOnly = false, int page = 1)
    {
        var userId = CurrentUserId;
        var query = _db.Notifications.AsNoTracking().Where(n => n.UserId == userId);
        if (unreadOnly) query = query.Where(n => !n.IsRead);

        var total = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var items = await query
            .OrderByDescending(n => n.CreatedAt)
            .Skip((page - 1) * PageSize).Take(PageSize)
            .Select(n => new NotificationRow
            {
                NotificationId = n.NotificationId,
                TrendId = n.TrendId,
                Message = n.Message,
                CreatedAt = n.CreatedAt,
                IsRead = n.IsRead
            }).ToListAsync();

        return View(new NotificationListViewModel
        {
            Items = items,
            Page = page,
            TotalPages = totalPages,
            UnreadOnly = unreadOnly
        });
    }

    // fetch/update status (mark as read)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(int id, bool unreadOnly = false, int page = 1)
    {
        var userId = CurrentUserId;
        var n = await _db.Notifications.FirstOrDefaultAsync(x => x.NotificationId == id && x.UserId == userId);
        if (n == null) return NotFound();

        n.IsRead = true;
        await _db.SaveChangesAsync();
        return RedirectToAction(nameof(Index), new { unreadOnly, page });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead()
    {
        var userId = CurrentUserId;
        await _db.Notifications
            .Where(n => n.UserId == userId && !n.IsRead)
            .ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));

        TempData["Success"] = "All notifications marked as read.";
        return RedirectToAction(nameof(Index));
    }
}