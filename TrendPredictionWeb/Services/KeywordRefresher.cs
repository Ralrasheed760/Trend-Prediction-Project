using System.Collections.Concurrent;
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

public record KeywordRefreshReport(RefreshOutcome Outcome, int Notifications = 0);

public class KeywordRefresher
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<KeywordRefresher> _logger;

    private readonly ConcurrentDictionary<string, byte> _running = new();

    public KeywordRefresher(IServiceScopeFactory scopeFactory, ILogger<KeywordRefresher> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<T> RunExclusiveAsync<T>(Func<Task<T>> action, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            return await action();
        }
        finally
        {
            Gate.Release();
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

        try
        {
            using var scope = _scopeFactory.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TrendPredictionDbContext>();
            var client = scope.ServiceProvider.GetRequiredService<FastApiClient>();
            var notifier = scope.ServiceProvider.GetRequiredService<TrendChangeNotifier>();

            TrendSnapshot? before;
            RefreshResult? result;

            await Gate.WaitAsync(ct);
            try
            {
                before = await GetSnapshotAsync(db, categoryId, keyword, ct);

                if (onlyIfNoTrend && before != null)
                {
                    _logger.LogInformation("Keyword {Keyword} already has a trend. Skipping.", keyword);
                    return new KeywordRefreshReport(RefreshOutcome.Skipped);
                }

                result = await client.RefreshKeywordAsync(categoryId, keyword, ct);
            }
            finally
            {
                Gate.Release();
            }

            if (result is not { IsCompleted: true })
            {
                _logger.LogWarning("Keyword {Keyword} refresh failed. Status: {Status}",
                    keyword, result?.Status ?? "no response");
                return new KeywordRefreshReport(RefreshOutcome.Failed);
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
                notified);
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