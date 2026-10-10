using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class Bookmark
{
    public int BookmarkId { get; set; }

    public int UserId { get; set; }

    public int TrendId { get; set; }

    public DateTime SavedDate { get; set; }

    public virtual Trend Trend { get; set; } = null!;

    public virtual User User { get; set; } = null!;
}
