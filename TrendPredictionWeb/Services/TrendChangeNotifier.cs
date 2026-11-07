using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

public class TrendChangeNotifier
{
    private readonly TrendPredictionDbContext _db;
    private readonly ILogger<TrendChangeNotifier> _logger;

    public TrendChangeNotifier(TrendPredictionDbContext db, ILogger<TrendChangeNotifier> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<int> NotifyAsync(
        int trendId, int categoryId, string trendName,
        string? oldPrediction, string newPrediction,
        CancellationToken ct = default)
    {
        var bookmarkUsers = await _db.Bookmarks
            .AsNoTracking()
            .Where(b => b.TrendId == trendId)
            .Select(b => b.UserId)
            .ToListAsync(ct);

        var preferenceUsers = await _db.Preferences
            .AsNoTracking()
            .Where(p => p.CategoryId == categoryId &&
                        (!p.Keywords.Any() || p.Keywords.Any(k => k.Keyword1 == trendName)))
            .Select(p => p.UserId)
            .ToListAsync(ct);

        var userIds = bookmarkUsers.Union(preferenceUsers).Distinct().ToList();
        if (userIds.Count == 0) return 0;

        var message = oldPrediction == null
            ? $"{trendName}: new prediction is {newPrediction}."
            : $"{trendName}: prediction changed from {oldPrediction} to {newPrediction}.";

        var now = DateTime.UtcNow;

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