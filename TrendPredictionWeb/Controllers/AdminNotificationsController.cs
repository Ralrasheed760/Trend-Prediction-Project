using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;

[Authorize(Roles = "Admin")]
public class AdminNotificationsController : Controller
{
    private const int PageSize = 20;
    private readonly TrendPredictionDbContext _db;
    public AdminNotificationsController(TrendPredictionDbContext db) => _db = db;

    // notification logs request -> notification records
    public async Task<IActionResult> Index(string? status, string? search, int page = 1)
    {
        var query = from n in _db.Notifications.AsNoTracking()
                    join u in _db.Users.AsNoTracking() on n.UserId equals u.UserId
                    select new NotificationRow
                    {
                        NotificationId = n.NotificationId,
                        UserEmail = u.Email,
                        TrendId = n.TrendId,
                        Message = n.Message,
                        CreatedAt = n.CreatedAt,
                        IsRead = n.IsRead
                    };

        if (status == "unread") query = query.Where(r => !r.IsRead);
        else if (status == "read") query = query.Where(r => r.IsRead);

        if (!string.IsNullOrWhiteSpace(search))
        {
            search = search.Trim();
            query = query.Where(r => r.UserEmail!.Contains(search));
        }

        var total = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var items = await query.OrderByDescending(r => r.CreatedAt)
                               .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync();

        return View(new NotificationListViewModel
        {
            Items = items,
            Page = page,
            TotalPages = totalPages,
            Status = status,
            Search = search
        });
    }

    // manage records (delete)
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id, string? status, string? search, int page = 1)
    {
        await _db.Notifications.Where(n => n.NotificationId == id).ExecuteDeleteAsync();
        TempData["Success"] = "Notification deleted.";
        return RedirectToAction(nameof(Index), new { status, search, page });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteRead()
    {
        var count = await _db.Notifications.Where(n => n.IsRead).ExecuteDeleteAsync();
        TempData["Success"] = $"{count} read notification(s) deleted.";
        return RedirectToAction(nameof(Index));
    }
}