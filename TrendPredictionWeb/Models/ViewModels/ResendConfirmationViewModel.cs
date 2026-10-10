using System.ComponentModel.DataAnnotations;

namespace TrendPredictionWeb.Models.ViewModels;

public class ResendConfirmationViewModel
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";
}