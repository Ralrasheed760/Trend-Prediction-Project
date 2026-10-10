using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class Report
{
    public int ReportId { get; set; }

    public int UserId { get; set; }

    public int TrendId { get; set; }

    public DateTime GeneratedAt { get; set; }

    public string Format { get; set; } = null!;

    public virtual Trend Trend { get; set; } = null!;

    public virtual User User { get; set; } = null!;
}
