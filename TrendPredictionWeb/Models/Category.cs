using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class Category
{
    public int CategoryId { get; set; }

    public string Name { get; set; } = null!;

    public string? Description { get; set; }

    public virtual ICollection<Keyword> Keywords { get; set; } = new List<Keyword>();

    public virtual ICollection<Preference> Preferences { get; set; } = new List<Preference>();

    public virtual ICollection<RawDatum> RawData { get; set; } = new List<RawDatum>();

    public virtual ICollection<Trend> Trends { get; set; } = new List<Trend>();
}
