using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

// يلتقط الكلمات الجديدة (نشطة وبدون ترند) ويحللها فوراً بدون انتظار دورة الـ 24 ساعة
public class NewKeywordWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly KeywordRefresher _refresher;
    private readonly IConfiguration _config;
    private readonly ILogger<NewKeywordWorker> _logger;

    // نتذكر محاولات كل كلمة عشان ما نكرر الفاشلة بلا حدود
    private sealed class Attempt
    {
        public int Count;
        public DateTime LastUtc;
    }

    private readonly Dictionary<string, Attempt> _attempts = new();

    public NewKeywordWorker(
        IServiceScopeFactory scopeFactory,
        KeywordRefresher refresher,
        IConfiguration config,
        ILogger<NewKeywordWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _refresher = refresher;
        _config = config;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_config.GetValue("NewKeywords:Enabled", true))
        {
            _logger.LogInformation("New keyword worker is disabled.");
            return;
        }

        var poll = TimeSpan.FromSeconds(_config.GetValue("NewKeywords:PollSeconds", 30));

        try
        {
            // مهلة قصيرة عند التشغيل عشان الموقع يكمل إقلاعه
            await Task.Delay(TimeSpan.FromSeconds(15), stoppingToken);

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessPendingAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "New keyword check failed");
                }

                await Task.Delay(poll, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // الموقع يتوقف: نخرج بهدوء
        }
    }

    private async Task ProcessPendingAsync(CancellationToken ct)
    {
        var maxAttempts = _config.GetValue("NewKeywords:MaxAttempts", 3);
        var retryAfter = TimeSpan.FromMinutes(_config.GetValue("NewKeywords:RetryMinutes", 10));
        var maxPerPoll = _config.GetValue("NewKeywords:MaxPerPoll", 5);

        List<(int CategoryId, string Name)> pending;

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();

            // كلمات نشطة ما لها ترند في التصنيف نفسه
            var rows = await db.Keywords
                .AsNoTracking()
                .Where(k => k.Status == "Active" &&
                            !db.Trends.Any(t => t.CategoryId == k.CategoryId && t.Name == k.Keyword1))
                .Select(k => new { k.CategoryId, Name = k.Keyword1 })
                .Distinct()
                .OrderBy(k => k.CategoryId)
                .ThenBy(k => k.Name)
                .ToListAsync(ct);

            pending = rows.Select(r => (r.CategoryId, r.Name)).ToList();
        }

        var processed = 0;

        foreach (var (categoryId, name) in pending)
        {
            ct.ThrowIfCancellationRequested();

            if (processed >= maxPerPoll)
                break;

            var key = $"{categoryId}:{name.Trim().ToLowerInvariant()}";

            if (_attempts.TryGetValue(key, out var attempt))
            {
                // وصلت الحد الأقصى: ما نحاول إلا بعد إعادة تشغيل الموقع
                if (attempt.Count >= maxAttempts)
                    continue;

                // لسا ما مرّ وقت كفاية على المحاولة السابقة
                if (DateTime.UtcNow - attempt.LastUtc < retryAfter)
                    continue;
            }

            processed++;
            _logger.LogInformation("New keyword detected: {Keyword} (category {CategoryId}). Analyzing now.",
                name, categoryId);

            var report = await _refresher.RefreshAsync(categoryId, name, ct);

            switch (report.Outcome)
            {
                case RefreshOutcome.Completed:
                case RefreshOutcome.Partial:
                    _attempts.Remove(key);
                    _logger.LogInformation("New keyword {Keyword} analyzed. Outcome: {Outcome}",
                        name, report.Outcome);
                    break;

                case RefreshOutcome.Failed:
                    attempt ??= new Attempt();
                    attempt.Count++;
                    attempt.LastUtc = DateTime.UtcNow;
                    _attempts[key] = attempt;

                    if (attempt.Count >= maxAttempts)
                        _logger.LogWarning("New keyword {Keyword} failed {Count} times. Giving up until restart.",
                            name, attempt.Count);
                    else
                        _logger.LogWarning("New keyword {Keyword} failed (attempt {Count}/{Max}). Will retry later.",
                            name, attempt.Count, maxAttempts);
                    break;

                case RefreshOutcome.Skipped:
                    // كلمة ثانية شغالة عليها: نتركها، ولا نحسبها محاولة
                    break;
            }
        }
    }
}