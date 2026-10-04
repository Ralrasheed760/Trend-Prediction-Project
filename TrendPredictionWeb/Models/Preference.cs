using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class Preference
{
    public int PreferenceId { get; set; }

    public int UserId { get; set; }

    public int CategoryId { get; set; }

    public DateTime CreatedAt { get; set; }

    public virtual Category Category { get; set; } = null!;

    public virtual User User { get; set; } = null!;

    public virtual ICollection<Keyword> Keywords { get; set; } = new List<Keyword>();
}
