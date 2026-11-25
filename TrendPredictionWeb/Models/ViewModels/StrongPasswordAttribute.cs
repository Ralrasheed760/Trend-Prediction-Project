using System.ComponentModel.DataAnnotations;

namespace TrendPredictionWeb.Models.ViewModels
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
    public sealed class StrongPasswordAttribute : ValidationAttribute
    {
        public StrongPasswordAttribute()
            : base("Password must contain at least one letter and one number.")
        {
        }

        public override bool IsValid(object? value)
        {
            if (value is null) return true;            // [Required] يتكفل بالفراغ
            if (value is not string s) return false;
            if (s.Length == 0) return true;            // [Required] يتكفل بالفراغ

            bool hasLetter = false, hasDigit = false;
            foreach (var c in s)
            {
                if (char.IsLetter(c)) hasLetter = true;
                else if (char.IsDigit(c)) hasDigit = true;
                if (hasLetter && hasDigit) return true;
            }
            return false;
        }
    }
}