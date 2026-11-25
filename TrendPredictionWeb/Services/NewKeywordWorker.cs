using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

public class NewKeywordWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly KeywordRefresher _refresher;
    private readonly IConfiguration _config;
    private readonly ILogger<NewKeywordWorker> _logger;

    private sealed class Attempt
    {
        public int Count;
        public DateTime LastUtc;
    }

    private sealed record BatchItem(int CategoryId, string Name, string Key);

    private sealed record BatchResult(BatchItem Item, RefreshOutcome Outcome, TimeSpan Duration);

    // Only touched from ProcessPendingAsync (after each batch finishes), never from the parallel tasks.
    private readonly Dictionary<string, Attempt> _attempts = new();

    private int _batchNumber;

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
        }
    }

    // One batch per poll: up to BatchSize keywords run at the same time, and the next batch
    // starts only after every keyword of the current batch has finished (success or failure).
    private async Task ProcessPendingAsync(CancellationToken ct)
    {
        var maxAttempts = _config.GetValue("NewKeywords:MaxAttempts", 3);
        var retryAfter = TimeSpan.FromMinutes(_config.GetValue("NewKeywords:RetryMinutes", 10));
        var batchSize = Math.Max(1, _config.GetValue("NewKeywords:BatchSize", 10));

        List<(int CategoryId, string Name)> pending;

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();

            // A keyword is "pending" until a trend exists for it.
            // Being saved in the Keywords table does NOT mean it was analyzed.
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

        var batch = new List<BatchItem>();

        foreach (var (categoryId, name) in pending)
        {
            var key = $"{categoryId}:{name.Trim().ToLowerInvariant()}";

            if (_attempts.TryGetValue(key, out var attempt))
            {
                if (attempt.Count >= maxAttempts)
                    continue;

                if (DateTime.UtcNow - attempt.LastUtc < retryAfter)
                    continue;
            }

            batch.Add(new BatchItem(categoryId, name, key));

            if (batch.Count >= batchSize)
                break;
        }

        if (batch.Count == 0)
            return;

        var batchNo = ++_batchNumber;
        var started = DateTime.UtcNow;
        var sw = Stopwatch.StartNew();

        _logger.LogInformation(
            "Batch #{Batch} started at {Start:u}: {Count} keyword(s) (pending in queue: {Pending}, max concurrent: {Max}).",
            batchNo, started, batch.Count, pending.Count, _refresher.MaxConcurrent);

        var tasks = batch.Select(item => AnalyzeAsync(batchNo, item, ct)).ToList();
        var results = await Task.WhenAll(tasks);

        // Record each keyword's result independently, after the whole batch is done.
        var completed = 0;
        var partial = 0;
        var failed = 0;
        var skipped = 0;

        foreach (var r in results)
        {
            switch (r.Outcome)
            {
                case RefreshOutcome.Completed:
                    completed++;
                    RecordAttempt(r.Item.Key, maxAttempts, r.Item.Name, analyzedWithoutTrendWarning: true);
                    break;

                case RefreshOutcome.Partial:
                    partial++;
                    RecordAttempt(r.Item.Key, maxAttempts, r.Item.Name, analyzedWithoutTrendWarning: true);
                    break;

                case RefreshOutcome.Failed:
                    failed++;
                    RecordAttempt(r.Item.Key, maxAttempts, r.Item.Name, analyzedWithoutTrendWarning: false);
                    break;

                case RefreshOutcome.Skipped:
                    skipped++;
                    break;
            }

            _logger.LogInformation(
                "Batch #{Batch} | {Keyword} (category {CategoryId}) | {Outcome} | {Seconds:0.0}s",
                batchNo, r.Item.Name, r.Item.CategoryId, r.Outcome, r.Duration.TotalSeconds);
        }

        _logger.LogInformation(
            "Batch #{Batch} finished at {End:u} in {Seconds:0.0}s: completed={Completed}, partial={Partial}, failed={Failed}, skipped={Skipped}.",
            batchNo, DateTime.UtcNow, sw.Elapsed.TotalSeconds, completed, partial, failed, skipped);
    }

    private async Task<BatchResult> AnalyzeAsync(int batchNo, BatchItem item, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();

        try
        {
            var report = await _refresher.RefreshAsync(item.CategoryId, item.Name, ct, onlyIfNoTrend: true);
            return new BatchResult(item, report.Outcome, sw.Elapsed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Batch #{Batch}: keyword {Keyword} threw an exception.", batchNo, item.Name);
            return new BatchResult(item, RefreshOutcome.Failed, sw.Elapsed);
        }
    }

    // Every analysis attempt counts, including "completed" ones. If a keyword still has no trend
    // after MaxAttempts, we stop sending it (until the app restarts) instead of looping forever.
    private void RecordAttempt(string key, int maxAttempts, string name, bool analyzedWithoutTrendWarning)
    {
        if (!_attempts.TryGetValue(key, out var attempt))
            attempt = new Attempt();

        attempt.Count++;
        attempt.LastUtc = DateTime.UtcNow;
        _attempts[key] = attempt;

        // A first, successful analysis normally creates the trend and the keyword leaves the queue,
        // so only warn about "analyzed but no trend" when the same keyword came back again.
        var shouldWarn = attempt.Count >= maxAttempts && (!analyzedWithoutTrendWarning || attempt.Count > 1);

        if (shouldWarn)
        {
            _logger.LogWarning(
                analyzedWithoutTrendWarning
                    ? "Keyword {Keyword} was analyzed {Count} time(s) but still has no trend. Giving up until restart."
                    : "Keyword {Keyword} failed {Count} time(s). Giving up until restart.",
                name, attempt.Count);
        }
    }
}