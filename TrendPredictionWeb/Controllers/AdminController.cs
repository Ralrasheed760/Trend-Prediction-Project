using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.ViewModels;

[Authorize(Roles = "Admin")]
public class AdminController : Controller
{
    private readonly TrendPredictionDbContext _db;
    public AdminController(TrendPredictionDbContext db) => _db = db;

    private int CurrentUserId => int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public async Task<IActionResult> Index()
    {
        ViewBag.TotalUsers = await _db.Users.CountAsync();
        ViewBag.ActiveUsers = await _db.Users.CountAsync(u => u.AccountStatus == "Active");
        // تم إضافة Pending لتظهر ضمن الحسابات غير النشطة أو المعلقة في الداشبورد
        ViewBag.SuspendedUsers = await _db.Users.CountAsync(u => u.AccountStatus == "Suspended" || u.AccountStatus == "Pending");
        ViewBag.Categories = await _db.Categories.CountAsync();
        ViewBag.Keywords = await _db.Keywords.CountAsync();
        return View();
    }

    // 7.3 View Users
    public async Task<IActionResult> Users(string? q)
    {
        var query = _db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(q))
        {
            q = q.Trim();
            query = query.Where(u => u.FullName.Contains(q) || u.Email.Contains(q));
        }

        var users = await query.OrderBy(u => u.UserId).ToListAsync();
        var adminIds = await _db.Admins.Select(a => a.UserId).ToListAsync();

        ViewData["Query"] = q;
        return View(users.Select(u => new AdminUserRow
        {
            UserId = u.UserId,
            FullName = u.FullName,
            Email = u.Email,
            AccountStatus = u.AccountStatus,
            CreatedAt = u.CreatedAt,
            IsAdmin = adminIds.Contains(u.UserId)
        }).ToList());
    }

    // 7.4 Update User Status
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(int id, string status)
    {
        if (status != "Active" && status != "Suspended" && status != "Pending") return BadRequest();

        if (id == CurrentUserId)
        {
            TempData["Error"] = "You cannot change your own account status.";
            return RedirectToAction(nameof(Users));
        }

        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound();

        user.AccountStatus = status;
        await _db.SaveChangesAsync();

        TempData["Success"] = $"{user.FullName} is now {status}.";
        return RedirectToAction(nameof(Users));
    }

    // 7.5 Delete User
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        if (id == CurrentUserId)
        {
            TempData["Error"] = "You cannot delete your own account.";
            return RedirectToAction(nameof(Users));
        }

        if (await _db.Admins.AnyAsync(a => a.UserId == id))
        {
            TempData["Error"] = "Admin accounts cannot be deleted. Suspend the account instead.";
            return RedirectToAction(nameof(Users));
        }

        var user = await _db.Users.FindAsync(id);
        if (user == null) return NotFound();

        try
        {
            await using var tx = await _db.Database.BeginTransactionAsync();

            var prefs = await _db.Preferences.Include(p => p.Keywords)
                                 .Where(p => p.UserId == id).ToListAsync();
            _db.Preferences.RemoveRange(prefs);

            _db.Bookmarks.RemoveRange(await _db.Bookmarks.Where(b => b.UserId == id).ToListAsync());
            _db.Notifications.RemoveRange(await _db.Notifications.Where(n => n.UserId == id).ToListAsync());
            _db.Reports.RemoveRange(await _db.Reports.Where(r => r.UserId == id).ToListAsync());

            // [Amshaa] Added: also delete the user's period reports (daily/weekly/monthly/yearly),
            // otherwise the user cannot be deleted once they have generated one.
            await _db.PeriodReports.Where(r => r.UserId == id).ExecuteDeleteAsync();

            foreach (var k in await _db.Keywords.Where(k => k.CreatedByUserId == id).ToListAsync())
                k.CreatedByUserId = null;

            _db.Users.Remove(user);
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            TempData["Success"] = "User deleted.";
        }
        catch (DbUpdateException)
        {
            TempData["Error"] = "This user is linked to other data and cannot be deleted. Suspend the account instead.";
        }

        return RedirectToAction(nameof(Users));
    }
}