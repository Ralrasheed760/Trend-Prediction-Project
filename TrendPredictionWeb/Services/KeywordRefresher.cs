using System.Collections.Concurrent;
using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using TrendPredictionWeb.Models;

namespace TrendPredictionWeb.Services;

public enum RefreshOutcome
{
    Skipped,
    Completed,
    Partial,
    Failed
}

// Duration was added so the batch log can show how long each keyword took.
public record KeywordRefreshReport(RefreshOutcome Outcome, int Notifications = 0, TimeSpan Duration = default);

public class KeywordRefresher
{
    // Limits how many keyword analyses run at the same time (was 1).
    // Configure with "Processing:MaxConcurrent" in appsettings.json (default 10).
    private readonly SemaphoreSlim _gate;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<KeywordRefresher> _logger;

    // Prevents the same keyword from being analyzed twice at the same time
    // (manual registration, background worker and daily refresh all share this).
    private readonly ConcurrentDictionary<string, byte> _running = new();

    public int MaxConcurrent { get; }

    public KeywordRefresher(
        IServiceScopeFactory scopeFactory,
        ILogger<KeywordRefresher> logger,
        IConfiguration config)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;

        MaxConcurrent = Math.Max(1, config.GetValue("Processing:MaxConcurrent", 10));
        _gate = new SemaphoreSlim(MaxConcurrent, MaxConcurrent);

        _logger.LogInformation("KeywordRefresher: up to {Max} concurrent analyses.", MaxConcurrent);
    }

    // Kept for compatibility with existing callers. The name is historical:
    // it now allows up to MaxConcurrent operations at the same time.
    public async Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return await action();
        }
        finally
        {
            _gate.Release();
        }
    }

    public IDisposable? TryReserve(int categoryId, string keyword)
    {
        var key = $"{categoryId}:{keyword.Trim().ToLowerInvariant()}";
        if (!_running.TryAdd(key, 0)) return null;
        return new Reservation(() => _running.TryRemove(key, out _));
    }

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

    private sealed record TrendSnapshot(int TrendId, string? Prediction);

    public async Task<KeywordRefreshReport> RefreshAsync(
        int categoryId, string keyword, CancellationToken ct, bool onlyIfNoTrend = false)
    {
        var key = $"{categoryId}:{keyword.Trim().ToLowerInvariant()}";

        if (!_running.TryAdd(key, 0))
        {
            _logger.LogInformation("Keyword {Keyword} is already being refreshed. Skipping.", keyword);
            return new KeywordRefreshReport(RefreshOutcome.Skipped);
        }

        var sw = Stopwatch.StartNew();

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();
            var client = scope.ServiceProvider.GetRequiredService<FastApiClient>();
            var notifier = scope.ServiceProvider.GetRequiredService<TrendChangeNotifier>();

            TrendSnapshot? before;
            RefreshResult? result;

            await _gate.WaitAsync(ct);
            try
            {
                before = await GetSnapshotAsync(db, categoryId, keyword, ct);

                if (onlyIfNoTrend && before != null)
                {
                    _logger.LogInformation("Keyword {Keyword} already has a trend. Skipping.", keyword);
                    return new KeywordRefreshReport(RefreshOutcome.Skipped, 0, sw.Elapsed);
                }

                result = await client.RefreshKeywordAsync(categoryId, keyword, ct);
            }
            finally
            {
                _gate.Release();
            }

            if (result is not { IsCompleted: true })
            {
                _logger.LogWarning("Keyword {Keyword} refresh failed. Status: {Status}",
                    keyword, result?.Status ?? "no response");
                return new KeywordRefreshReport(RefreshOutcome.Failed, 0, sw.Elapsed);
            }

            if (result.IsPartial)
            {
                _logger.LogWarning("Keyword {Keyword} refreshed partially. Failed sources: {Sources}",
                    keyword, string.Join(", ", result.FailedSources ?? new List<string>()));
            }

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
                _logger.LogError(ex, "Notification step failed for keyword {Keyword}", keyword);
            }

            return new KeywordRefreshReport(
                result.IsPartial ? RefreshOutcome.Partial : RefreshOutcome.Completed,
                notified,
                sw.Elapsed);
        }
        finally
        {
            _running.TryRemove(key, out _);
        }
    }

    private static Task<TrendSnapshot?> GetSnapshotAsync(
        TrendPredictionDbContext db, int categoryId, string name, CancellationToken ct) =>
        db.Trends
            .AsNoTracking()
            .Where(t => t.CategoryId == categoryId && t.Name == name)
            .Select(t => new TrendSnapshot(t.TrendId, t.Prediction))
            .FirstOrDefaultAsync(ct);
}