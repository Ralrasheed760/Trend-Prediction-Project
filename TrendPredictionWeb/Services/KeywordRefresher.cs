using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

// نتيجة محاولة تحديث كلمة
public enum RefreshOutcome
{
    Skipped,    // كلمة ثانية شغالة عليها الحين، تخطيناها
    Completed,  // نجح التحليل كاملاً
    Partial,    // نجح لكن فشل مصدر أو أكثر
    Failed      // فشل التحليل
}

public record KeywordRefreshReport(RefreshOutcome Outcome, int Notifications = 0);

// خدمة واحدة تحدّث الكلمة وتمنع تكرار تشغيل نفس الكلمة بنفس الوقت
public class KeywordRefresher
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<KeywordRefresher> _logger;

    // الكلمات اللي تتحلل الحين (المفتاح = التصنيف + اسم الكلمة)
    private readonly ConcurrentDictionary<string, byte> _running = new();

    public KeywordRefresher(IServiceScopeFactory scopeFactory, ILogger<KeywordRefresher> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    // نحجز الكلمة أثناء إنشائها عبر /keywords، عشان الحارس ما يحللها مرة ثانية
    // يرجع null لو الكلمة شغالة عليها عملية الحين
    public IDisposable? TryReserve(int categoryId, string keyword)
    {
        var key = $"{categoryId}:{keyword.Trim().ToLowerInvariant()}";
        if (!_running.TryAdd(key, 0)) return null;
        return new Reservation(() => _running.TryRemove(key, out _));
    }

    // يفتح الباب للكلمة عند الانتهاء
    private sealed class Reservation : IDisposable
    {
        private readonly Action _release;
        private bool _done;
        public Reservation(Action release) => _release = release;
        public void Dispose()
        {
            if (_done) return;
            _done = true;
            _release();
        }
    }

    // لقطة بسيطة للترند: رقمه وتوقعه الحالي
    private sealed record TrendSnapshot(int TrendId, string? Prediction);

    public async Task<KeywordRefreshReport> RefreshAsync(
        int categoryId, string keyword, CancellationToken ct)
    {
        var key = $"{categoryId}:{keyword.Trim().ToLowerInvariant()}";

        // لو الكلمة شغالة الحين، ما نشغلها مرة ثانية
        if (!_running.TryAdd(key, 0))
        {
            _logger.LogInformation("Keyword {Keyword} is already being refreshed. Skipping.", keyword);
            return new KeywordRefreshReport(RefreshOutcome.Skipped);
        }

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();
            var client = scope.ServiceProvider.GetRequiredService<FastApiClient>();
            var notifier = scope.ServiceProvider.GetRequiredService<TrendChangeNotifier>();

            // التوقع قبل التحديث
            var before = await GetSnapshotAsync(db, categoryId, keyword, ct);

            var result = await client.RefreshKeywordAsync(categoryId, keyword, ct);

            if (result is not { IsCompleted: true })
            {
                // التحديث فشل: ما نرسل أي إشعار
                _logger.LogWarning("Keyword {Keyword} refresh failed. Status: {Status}",
                    keyword, result?.Status ?? "no response");
                return new KeywordRefreshReport(RefreshOutcome.Failed);
            }

            if (result.IsPartial)
            {
                _logger.LogWarning("Keyword {Keyword} refreshed partially. Failed sources: {Sources}",
                    keyword, string.Join(", ", result.FailedSources ?? new List<string>()));
            }

            // التوقع بعد التحديث: لو تغيّر نرسل إشعارات
            var notified = 0;
            try
            {
                var after = await GetSnapshotAsync(db, categoryId, keyword, ct);

                if (before?.Prediction != null &&
                    after?.Prediction != null &&
                    !string.Equals(before.Prediction, after.Prediction, StringComparison.OrdinalIgnoreCase))
                {
                    notified = await notifier.NotifyAsync(
                        after.TrendId, categoryId, keyword,
                        before.Prediction, after.Prediction, ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // فشل الإشعار ما يخرب نتيجة التحديث
                _logger.LogError(ex, "Notification step failed for keyword {Keyword}", keyword);
            }

            return new KeywordRefreshReport(
                result.IsPartial ? RefreshOutcome.Partial : RefreshOutcome.Completed,
                notified);
        }
        finally
        {
            // نفتح الباب للكلمة مرة ثانية مهما صار
            _running.TryRemove(key, out _);
        }
    }

    // نقرأ توقع الترند الحالي من القاعدة (دايمًا قراءة جديدة)
    private static Task<TrendSnapshot?> GetSnapshotAsync(
        TrendPredictionDbContext db, int categoryId, string name, CancellationToken ct) =>
        db.Trends
            .AsNoTracking()
            .Where(t => t.CategoryId == categoryId && t.Name == name)
            .Select(t => new TrendSnapshot(t.TrendId, t.Prediction))
            .FirstOrDefaultAsync(ct);
}