using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class DataSource
{
    public int DataSourceId { get; set; }

    public string SourceName { get; set; } = null!;

    public string SourceType { get; set; } = null!;

    public string SourceRole { get; set; } = null!;

    public string Status { get; set; } = null!;

    public int AdminId { get; set; }

    public DateTime? LastCheckedAt { get; set; }

    public string? LastError { get; set; }

    public virtual Admin Admin { get; set; } = null!;

    public virtual ICollection<RawDatum> RawData { get; set; } = new List<RawDatum>();

    public virtual ICollection<TrendEvidence> TrendEvidences { get; set; } = new List<TrendEvidence>();
}
