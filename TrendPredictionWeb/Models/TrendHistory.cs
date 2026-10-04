using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class TrendHistory
{
    public long TrendHistoryId { get; set; }

    public int TrendId { get; set; }

    public decimal? GrowthRate { get; set; }

    public decimal? SentimentScore { get; set; }

    public decimal? ConfidenceScore { get; set; }

    public long? Engagement { get; set; }

    public DateTime RecordedAt { get; set; }

    public long? Volume { get; set; }

    public decimal? Velocity { get; set; }

    public decimal? RelevanceScore { get; set; }

    public decimal? TrendScore { get; set; }

    public virtual Trend Trend { get; set; } = null!;
}
