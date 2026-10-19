using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

public class TrendRefreshService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<TrendRefreshService> _logger;

    public TrendRefreshService(
        IServiceScopeFactory scopeFactory,
        IConfiguration config,
        ILogger<TrendRefreshService> logger)
    {
        _scopeFactory = scopeFactory;
        _config = config;
        _logger = logger;
    }

    // لقطة بسيطة للترند: رقمه وتوقعه الحالي
    private sealed record TrendSnapshot(int TrendId, string? Prediction);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromHours(_config.GetValue("FastApi:RefreshIntervalHours", 24.0));
        var runOnStartup = _config.GetValue("FastApi:RunOnStartup", false);

        try
        {
            if (!runOnStartup)
                await Task.Delay(interval, stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunCycleAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Refresh cycle crashed");
                }

                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // الموقع يتوقف: نخرج بهدوء
        }
    }

    private async Task RunCycleAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();
        var client = scope.ServiceProvider.GetRequiredService<FastApiClient>();
        var notifier = scope.ServiceProvider.GetRequiredService<TrendChangeNotifier>();

        var query = db.Keywords
            .AsNoTracking()
            .Where(k => k.Status == "Active")
            .Select(k => new { k.CategoryId, Name = k.Keyword1 })
            .Distinct()
            .OrderBy(k => k.CategoryId)
            .ThenBy(k => k.Name);

        var max = _config.GetValue("FastApi:MaxKeywordsPerCycle", 0);
        var keywords = max > 0
            ? await query.Take(max).ToListAsync(ct)
            : await query.ToListAsync(ct);

        _logger.LogInformation("Refresh cycle started. Keywords: {Count}", keywords.Count);

        int ok = 0, partial = 0, failed = 0, notified = 0;

        foreach (var k in keywords)
        {
            ct.ThrowIfCancellationRequested();

            // التوقع قبل التحديث
            var before = await GetSnapshotAsync(db, k.CategoryId, k.Name, ct);

            var result = await client.RefreshKeywordAsync(k.CategoryId, k.Name, ct);

            if (result is { IsCompleted: true })
            {
                ok++;
                if (result.IsPartial)
                {
                    partial++;
                    _logger.LogWarning("Keyword {Keyword} refreshed partially. Failed sources: {Sources}",
                        k.Name, string.Join(", ", result.FailedSources ?? new List<string>()));
                }

                // التوقع بعد التحديث: لو تغيّر نرسل إشعارات
                try
                {
                    var after = await GetSnapshotAsync(db, k.CategoryId, k.Name, ct);

                    if (before?.Prediction != null &&
                        after?.Prediction != null &&
                        !string.Equals(before.Prediction, after.Prediction, StringComparison.OrdinalIgnoreCase))
                    {
                        notified += await notifier.NotifyAsync(
                            after.TrendId, k.CategoryId, k.Name,
                            before.Prediction, after.Prediction, ct);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    // فشل الإشعار ما يوقف باقي التحديثات
                    _logger.LogError(ex, "Notification step failed for keyword {Keyword}", k.Name);
                }
            }
            else
            {
                // التحديث فشل: ما نرسل أي إشعار
                failed++;
                _logger.LogWarning("Keyword {Keyword} refresh failed. Status: {Status}",
                    k.Name, result?.Status ?? "no response");
            }
        }

        _logger.LogInformation(
            "Refresh cycle done. Success: {Ok}, Partial: {Partial}, Failed: {Failed}, Notifications: {Notified}",
            ok, partial, failed, notified);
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