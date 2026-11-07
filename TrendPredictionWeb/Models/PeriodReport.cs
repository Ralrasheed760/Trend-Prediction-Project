using System;

namespace TrendPredictionWeb.Models;

public partial class PeriodReport
{
    public int PeriodReportId { get; set; }

    public int UserId { get; set; }

    public string ReportType { get; set; } = null!;

    public int? CategoryId { get; set; }

    public string? Prediction { get; set; }

    public int MinStrength { get; set; }

    public string Format { get; set; } = null!;

    public DateTime GeneratedAt { get; set; }

    public string FileName { get; set; } = null!;

    public byte[] FileData { get; set; } = null!;
}