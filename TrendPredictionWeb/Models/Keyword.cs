using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class Keyword
{
    public int KeywordId { get; set; }

    public int CategoryId { get; set; }

    public string Keyword1 { get; set; } = null!;

    public string KeywordType { get; set; } = null!;

    public int? CreatedByUserId { get; set; }

    public string Status { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public virtual Category Category { get; set; } = null!;

    public virtual User? CreatedByUser { get; set; }

    public virtual ICollection<Preference> Preferences { get; set; } = new List<Preference>();
}
