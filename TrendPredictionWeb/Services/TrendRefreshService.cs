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
                    // المسار الأول: تحديث الكلمات النشطة
                    await RunCycleAsync(stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex, "Refresh cycle crashed");
                }

                try
                {
                    // المسار الثاني: اكتشاف منتجات جديدة (Discovery)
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
            // الموقع يتوقف: نخرج بهدوء
        }
    }

    private async Task RunCycleAsync(CancellationToken ct)
    {
        List<(int CategoryId, string Name)> keywords;

        using (var scope = _scopeFactory.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();

            var query = db.Keywords
                .AsNoTracking()
                .Where(k => k.Status == "Active")
                .Select(k => new { k.CategoryId, Name = k.Keyword1 })
                .Distinct()
                .OrderBy(k => k.CategoryId)
                .ThenBy(k => k.Name);

            var max = _config.GetValue("FastApi:MaxKeywordsPerCycle", 0);
            var rows = max > 0
                ? await query.Take(max).ToListAsync(ct)
                : await query.ToListAsync(ct);

            keywords = rows.Select(r => (r.CategoryId, r.Name)).ToList();
        }

        _logger.LogInformation("Refresh cycle started. Keywords: {Count}", keywords.Count);

        int ok = 0, partial = 0, failed = 0, skipped = 0, notified = 0;

        foreach (var (categoryId, name) in keywords)
        {
            ct.ThrowIfCancellationRequested();

            // "موظف الاستقبال" يتولى التحديث ومنع التكرار والإشعارات
            var report = await _refresher.RefreshAsync(categoryId, name, ct);

            switch (report.Outcome)
            {
                case RefreshOutcome.Completed:
                    ok++;
                    break;
                case RefreshOutcome.Partial:
                    ok++;
                    partial++;
                    break;
                case RefreshOutcome.Failed:
                    failed++;
                    break;
                case RefreshOutcome.Skipped:
                    skipped++;
                    break;
            }

            notified += report.Notifications;
        }

        _logger.LogInformation(
            "Refresh cycle done. Success: {Ok}, Partial: {Partial}, Failed: {Failed}, Skipped: {Skipped}, Notifications: {Notified}",
            ok, partial, failed, skipped, notified);
    }

    // المسار الثاني: نمر على كل التصنيفات ونطلب من رزان تكتشف وتحلل منتجات جديدة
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
                result = await client.AnalyzeCategoryAsync(categoryId, userId, maxCandidates, maxProducts, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // أي تصنيف يفشل ما يوقف الباقي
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

            // نسجل المنتجات اللي فشلت (مع سببها) عشان نعرف وين المشكلة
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