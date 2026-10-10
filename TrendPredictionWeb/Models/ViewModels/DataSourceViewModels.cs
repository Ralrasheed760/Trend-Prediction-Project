using System.ComponentModel.DataAnnotations;

namespace TrendPredictionWeb.Models.ViewModels;

public class DataSourceForm
{
    public int DataSourceId { get; set; }

    [Required, StringLength(100)]
    [Display(Name = "Source Name")]
    public string SourceName { get; set; } = "";

    [Required, StringLength(50)]
    [Display(Name = "Source Type")]
    public string SourceType { get; set; } = "";

    [Required]
    [Display(Name = "Role")]
    public string SourceRole { get; set; } = "Primary";
}

public class DataSourceRow
{
    public int DataSourceId { get; set; }
    public string SourceName { get; set; } = "";
    public string SourceType { get; set; } = "";
    public string SourceRole { get; set; } = "";
    public string Status { get; set; } = "";
    public DateTime? LastCheckedAt { get; set; }
    public string? LastError { get; set; }
}