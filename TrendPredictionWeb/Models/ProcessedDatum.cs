using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class ProcessedDatum
{
    public long ProcessedDataId { get; set; }

    public long RawDataId { get; set; }

    public string? CleanText { get; set; }

    public string? Keywords { get; set; }

    public string? Sentiment { get; set; }

    public decimal? RelevanceScore { get; set; }

    public DateTime ProcessedAt { get; set; }

    public long? Volume { get; set; }

    public decimal? Velocity { get; set; }

    public decimal? Engagement { get; set; }

    public virtual RawDatum RawData { get; set; } = null!;

    public virtual ICollection<TrendEvidence> TrendEvidences { get; set; } = new List<TrendEvidence>();
}
