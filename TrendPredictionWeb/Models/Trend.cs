using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class Trend
{
    public int TrendId { get; set; }

    public int CategoryId { get; set; }

    public string Name { get; set; } = null!;

    public string? Description { get; set; }

    public decimal? GrowthRate { get; set; }

    public decimal? SentimentScore { get; set; }

    public decimal? ConfidenceScore { get; set; }

    public string ValidationStatus { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public decimal? TrendScore { get; set; }

    public string? Prediction { get; set; }

    public virtual ICollection<Bookmark> Bookmarks { get; set; } = new List<Bookmark>();

    public virtual Category Category { get; set; } = null!;

    public virtual ICollection<Notification> Notifications { get; set; } = new List<Notification>();

    public virtual ICollection<Report> Reports { get; set; } = new List<Report>();

    public virtual ICollection<TrendEvidence> TrendEvidences { get; set; } = new List<TrendEvidence>();

    public virtual ICollection<TrendHistory> TrendHistories { get; set; } = new List<TrendHistory>();
}
