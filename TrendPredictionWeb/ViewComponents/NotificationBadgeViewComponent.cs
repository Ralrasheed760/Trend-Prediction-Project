using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TrendPredictionWeb.Models;

public class NotificationBadgeViewComponent : ViewComponent
{
    private readonly TrendPredictionDbContext _db;
    public NotificationBadgeViewComponent(TrendPredictionDbContext db) => _db = db;

    public async Task<IViewComponentResult> InvokeAsync()
    {
        var idValue = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!int.TryParse(idValue, out var userId))
            return Content(string.Empty);

        var unread = await _db.Notifications.CountAsync(n => n.UserId == userId && !n.IsRead);
        return View(unread);
    }
}