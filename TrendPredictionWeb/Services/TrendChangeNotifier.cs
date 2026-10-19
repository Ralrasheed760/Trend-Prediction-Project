using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

// مسؤولة عن إنشاء الإشعارات لما يتغير توقع ترند
public class TrendChangeNotifier
{
    private readonly TrendPredictionDbContext _db;
    private readonly ILogger<TrendChangeNotifier> _logger;

    public TrendChangeNotifier(TrendPredictionDbContext db, ILogger<TrendChangeNotifier> logger)
    {
        _db = db;
        _logger = logger;
    }

    // نرجع عدد الإشعارات اللي انحفظت
    public async Task<int> NotifyAsync(
        int trendId, int categoryId, string trendName,
        string? oldPrediction, string newPrediction,
        CancellationToken ct = default)
    {
        // 1) اللي حافظات هذا الترند
        var bookmarkUsers = await _db.Bookmarks
            .AsNoTracking()
            .Where(b => b.TrendId == trendId)
            .Select(b => b.UserId)
            .ToListAsync(ct);

        // 2) اللي تفضيلاتهم تطابق الترند (نفس الفئة، وإما بدون كلمات أو فيها اسم الترند)
        var preferenceUsers = await _db.Preferences
            .AsNoTracking()
            .Where(p => p.CategoryId == categoryId &&
                        (!p.Keywords.Any() || p.Keywords.Any(k => k.Keyword1 == trendName)))
            .Select(p => p.UserId)
            .ToListAsync(ct);

        // 3) ندمجهم بدون تكرار
        var userIds = bookmarkUsers.Union(preferenceUsers).Distinct().ToList();
        if (userIds.Count == 0) return 0;

        var message = oldPrediction == null
            ? $"{trendName}: new prediction is {newPrediction}."
            : $"{trendName}: prediction changed from {oldPrediction} to {newPrediction}.";

        var now = DateTime.UtcNow;

        // 4) إشعار غير مقروء لكل مستخدمة
        foreach (var userId in userIds)
        {
            _db.Notifications.Add(new Notification
            {
                UserId = userId,
                TrendId = trendId,
                Message = message,
                CreatedAt = now,
                IsRead = false
            });
        }

        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Created {Count} notification(s) for trend {Trend} ({Old} -> {New})",
            userIds.Count, trendName, oldPrediction ?? "none", newPrediction);

        return userIds.Count;
    }
}