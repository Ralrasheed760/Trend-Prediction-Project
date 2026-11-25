using System.ComponentModel.DataAnnotations;

namespace TrendPredictionWeb.Models.ViewModels
{
    public class RegisterViewModel
    {
        [Required, StringLength(100)]
        [ValidFullName]
        [Display(Name = "Full Name")]
        public string FullName { get; set; } = "";

        [Required, EmailAddress, StringLength(150)]
        public string Email { get; set; } = "";

        [Required, StringLength(100, MinimumLength = 8)]
        [StrongPassword]
        [DataType(DataType.Password)]
        public string Password { get; set; } = "";

        [Required, DataType(DataType.Password)]
        [Compare(nameof(Password), ErrorMessage = "Passwords do not match.")]
        [Display(Name = "Confirm Password")]
        public string ConfirmPassword { get; set; } = "";
    }
}