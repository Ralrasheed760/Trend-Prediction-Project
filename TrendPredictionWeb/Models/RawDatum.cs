using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class RawDatum
{
    public long RawDataId { get; set; }

    public int DataSourceId { get; set; }

    public string? ExternalId { get; set; }

    public string? TextContent { get; set; }

    public DateTime Timestamp { get; set; }

    public long? Engagement { get; set; }

    public DateTime CollectedAt { get; set; }

    public string? RawPayload { get; set; }

    public int CategoryId { get; set; }

    public virtual Category Category { get; set; } = null!;

    public virtual DataSource DataSource { get; set; } = null!;

    public virtual ICollection<ProcessedDatum> ProcessedData { get; set; } = new List<ProcessedDatum>();
}
