using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class Admin
{
    public int AdminId { get; set; }

    public int UserId { get; set; }

    public virtual ICollection<DataSource> DataSources { get; set; } = new List<DataSource>();

    public virtual User User { get; set; } = null!;
}
