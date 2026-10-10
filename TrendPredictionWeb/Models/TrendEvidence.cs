using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class TrendEvidence
{
    public long TrendEvidenceId { get; set; }

    public int TrendId { get; set; }

    public int DataSourceId { get; set; }

    public long? ProcessedDataId { get; set; }

    public decimal? EvidenceScore { get; set; }

    public DateTime CheckedAt { get; set; }

    public virtual DataSource DataSource { get; set; } = null!;

    public virtual ProcessedDatum? ProcessedData { get; set; }

    public virtual Trend Trend { get; set; } = null!;
}
