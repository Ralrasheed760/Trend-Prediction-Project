using System;
using System.Collections.Generic;

namespace TrendPredictionWeb.Models;

public partial class Notification
{
    public int NotificationId { get; set; }

    public int UserId { get; set; }

    public int TrendId { get; set; }

    public string Message { get; set; } = null!;

    public DateTime CreatedAt { get; set; }

    public bool IsRead { get; set; }

    public virtual Trend Trend { get; set; } = null!;

    public virtual User User { get; set; } = null!;
}
