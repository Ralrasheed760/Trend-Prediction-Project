using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;
using TrendPredictionWeb.Models.FastApi;

namespace TrendPredictionWeb.Services;

public class TrendRefreshService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly KeywordRefresher _refresher;
    private readonly IConfiguration _config;
    private readonly ILogger<TrendRefreshService> _logger;

    private sealed record CycleResult(
        int CategoryId, string Name, RefreshOutcome Outcome, TimeSpan Duration, int Notifications);

    public TrendRefreshService(
        IServiceScopeFactory scopeFactory,
        KeywordRefresher refresher,
        IConfiguration config,
        ILogger<TrendRefreshService> logger)
    {
        _scopeFactory = scopeFactory;
        _refresher = refresher;
        _config = config;
        _logger = logger;
    }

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

                try
                {
                    await RunDiscoveryAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Discovery cycle crashed");
                }

                await Task.Delay(interval, stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    // The daily cycle refreshes keywords that ALREADY have a trend.
    // Keywords without a trend belong to NewKeywordWorker (so the same keyword is not sent twice).
    // Keywords are processed in batches: every keyword of a batch runs at the same time and the
    // next batch starts only after the whole batch is finished.
    private async Task RunCycleAsync(CancellationToken ct)
    {
        List<(int CategoryId, string Name)> keywords;
        int waitingForWorker;

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();

            var active = db.Keywords
                .AsNoTracking()
                .Where(k => k.Status == "Active");

            var query = active
                .Where(k => db.Trends.Any(t => t.CategoryId == k.CategoryId && t.Name == k.Keyword1))
                .Select(k => new { k.CategoryId, Name = k.Keyword1 })
                .Distinct()
                .OrderBy(k => k.CategoryId)
                .ThenBy(k => k.Name);

            var max = _config.GetValue("FastApi:MaxKeywordsPerCycle", 0);
            var rows = max > 0
                ? await query.Take(max).ToListAsync(ct)
                : await query.ToListAsync(ct);

            keywords = rows.Select(r => (r.CategoryId, r.Name)).ToList();

            waitingForWorker = await active
                .Where(k => !db.Trends.Any(t => t.CategoryId == k.CategoryId && t.Name == k.Keyword1))
                .Select(k => new { k.CategoryId, Name = k.Keyword1 })
                .Distinct()
                .CountAsync(ct);
        }

        var batchSize = Math.Max(1, _config.GetValue("FastApi:RefreshBatchSize", 10));
        var pause = TimeSpan.FromSeconds(Math.Max(0, _config.GetValue("FastApi:BatchPauseSeconds", 0)));
        var batches = keywords.Chunk(batchSize).ToList();

        _logger.LogInformation(
            "Refresh cycle started. Keywords: {Count} in {Batches} batch(es) of up to {Size}. Left to the new-keyword queue: {Waiting}.",
            keywords.Count, batches.Count, batchSize, waitingForWorker);

        int ok = 0, partial = 0, failed = 0, skipped = 0, notified = 0;
        var cycleWatch = Stopwatch.StartNew();
        var batchNo = 0;

        foreach (var batch in batches)
        {
            ct.ThrowIfCancellationRequested();

            batchNo++;
            var started = DateTime.UtcNow;
            var sw = Stopwatch.StartNew();

            _logger.LogInformation(
                "Refresh batch #{Batch}/{Total} started at {Start:u}: {Count} keyword(s).",
                batchNo, batches.Count, started, batch.Length);

            var results = await Task.WhenAll(
                batch.Select(item => RefreshOneAsync(batchNo, item.CategoryId, item.Name, ct)));

            int bOk = 0, bPartial = 0, bFailed = 0, bSkipped = 0;

            foreach (var r in results)
            {
                switch (r.Outcome)
                {
                    case RefreshOutcome.Completed:
                        ok++; bOk++;
                        break;
                    case RefreshOutcome.Partial:
                        ok++; partial++; bPartial++;
                        break;
                    case RefreshOutcome.Failed:
                        failed++; bFailed++;
                        break;
                    case RefreshOutcome.Skipped:
                        skipped++; bSkipped++;
                        break;
                }

                notified += r.Notifications;

                _logger.LogInformation(
                    "Refresh batch #{Batch} | {Keyword} (category {CategoryId}) | {Outcome} | {Seconds:0.0}s",
                    batchNo, r.Name, r.CategoryId, r.Outcome, r.Duration.TotalSeconds);
            }

            _logger.LogInformation(
                "Refresh batch #{Batch} finished at {End:u} in {Seconds:0.0}s: completed={Completed}, partial={Partial}, failed={Failed}, skipped={Skipped}.",
                batchNo, DateTime.UtcNow, sw.Elapsed.TotalSeconds, bOk, bPartial, bFailed, bSkipped);

            if (pause > TimeSpan.Zero && batchNo < batches.Count)
                await Task.Delay(pause, ct);
        }

        _logger.LogInformation(
            "Refresh cycle done in {Seconds:0.0}s. Success: {Ok}, Partial: {Partial}, Failed: {Failed}, Skipped: {Skipped}, Notifications: {Notified}",
            cycleWatch.Elapsed.TotalSeconds, ok, partial, failed, skipped, notified);
    }

    private async Task<CycleResult> RefreshOneAsync(int batchNo, int categoryId, string name, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();

        try
        {
            var report = await _refresher.RefreshAsync(categoryId, name, ct);
            return new CycleResult(categoryId, name, report.Outcome, sw.Elapsed, report.Notifications);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Refresh batch #{Batch}: keyword {Keyword} threw an exception.", batchNo, name);
            return new CycleResult(categoryId, name, RefreshOutcome.Failed, sw.Elapsed, 0);
        }
    }

    private async Task RunDiscoveryAsync(CancellationToken ct)
    {
        if (!_config.GetValue("Discovery:Enabled", true))
        {
            _logger.LogInformation("Discovery is disabled. Skipping.");
            return;
        }

        var userId = _config.GetValue("Discovery:UserId", 0);
        if (userId < 1)
        {
            _logger.LogWarning("Discovery:UserId is missing or invalid. Skipping Discovery.");
            return;
        }

        var maxCandidates = _config.GetValue("Discovery:MaxCandidates", 20);
        var maxProducts = _config.GetValue("Discovery:MaxPipelineProducts", 3);

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();
        var client = scope.ServiceProvider.GetRequiredService<DiscoveryClient>();

        var categoryIds = await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.CategoryId)
            .Select(c => c.CategoryId)
            .ToListAsync(ct);

        _logger.LogInformation("Discovery started. Categories: {Count}", categoryIds.Count);

        int okCategories = 0, failedCategories = 0, skippedCategories = 0;
        int completed = 0, existing = 0, failedProducts = 0;

        foreach (var categoryId in categoryIds)
        {
            ct.ThrowIfCancellationRequested();

            DiscoveryAnalyzeDto? result;
            try
            {
                // Discovery takes one of the shared processing slots, so it never exceeds the global limit.
                result = await _refresher.RunExclusiveAsync(
                    () => client.AnalyzeCategoryAsync(categoryId, userId, maxCandidates, maxProducts, ct),
                    ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                failedCategories++;
                _logger.LogError(ex, "Discovery crashed for category {CategoryId}", categoryId);
                continue;
            }

            if (result == null)
            {
                failedCategories++;
                _logger.LogWarning("Discovery failed for category {CategoryId}: no response from FastAPI", categoryId);
                continue;
            }

            if (result.IsAlreadyRunning)
            {
                skippedCategories++;
                _logger.LogWarning("Discovery skipped for category {CategoryId}: another Discovery request is running", categoryId);
                continue;
            }

            if (!result.IsOk)
            {
                failedCategories++;
                _logger.LogWarning("Discovery failed for category {CategoryId}. Status: {Status}. Message: {Message}",
                    categoryId, result.Status, result.Message);
                continue;
            }

            okCategories++;
            completed += result.CompletedProducts;
            existing += result.ExistingProducts;
            failedProducts += result.FailedProducts;

            _logger.LogInformation(
                "Discovery category {CategoryId}: {Status}. Discovered {Total}, qualified {Qualified}, selected {Selected}, completed {Completed}, existing {Existing}, failed {Failed}",
                categoryId, result.Status, result.TotalCandidates, result.QualifiedCandidates,
                result.SelectedProducts, result.CompletedProducts, result.ExistingProducts, result.FailedProducts);

            foreach (var p in result.Results.Where(p => p.Status is not ("Completed" or "Existing")))
            {
                _logger.LogWarning("Discovery product {Keyword} in category {CategoryId} ended with status {Status}",
                    p.Keyword, categoryId, p.Status);
            }
        }

        _logger.LogInformation(
            "Discovery done. Categories OK: {Ok}, Failed: {Failed}, Skipped: {Skipped}. Products completed: {Completed}, existing: {Existing}, failed: {FailedProducts}",
            okCategories, failedCategories, skippedCategories, completed, existing, failedProducts);
    }
}