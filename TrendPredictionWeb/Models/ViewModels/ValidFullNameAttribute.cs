using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace TrendPredictionWeb.Models.ViewModels
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field | AttributeTargets.Parameter)]
    public sealed class ValidFullNameAttribute : ValidationAttribute
    {
        public ValidFullNameAttribute()
            : base("Full name can contain only Arabic or English letters, spaces, hyphens (-) and apostrophes ('), with at least 2 letters.")
        {
        }

        public override bool IsValid(object? value)
        {
            if (value is null) return true;                 // [Required] يتكفل بالفراغ
            if (value is not string s) return false;
            if (string.IsNullOrWhiteSpace(s)) return true;  // [Required] يتكفل بالمسافات فقط
            return FullNameRules.IsValid(s);
        }
    }

    public static class FullNameRules
    {
        // يحذف المسافات من الأطراف ويدمج المتكررة في مسافة واحدة
        public static string Normalize(string? name) =>
            Regex.Replace((name ?? "").Trim(), @"\s+", " ");

        private static bool IsLetter(char c) =>
            (c >= 'a' && c <= 'z') ||
            (c >= 'A' && c <= 'Z') ||
            (c >= '\u0621' && c <= '\u064A' && c != '\u0640'); // حروف عربية بدون التطويل

        private static bool IsJoiner(char c) =>
            c == '-' || c == '\'' || c == '\u2019'; // - و ' و ’ (كيبورد الجوال)

        public static bool IsValid(string? name)
        {
            var n = Normalize(name);
            if (n.Length == 0) return false;

            int letters = 0;
            for (int i = 0; i < n.Length; i++)
            {
                var c = n[i];

                if (IsLetter(c)) { letters++; continue; }
                if (c == ' ') continue;

                if (IsJoiner(c))
                {
                    // الشرطة والفاصلة العليا مسموحة فقط بين حرفين
                    if (i == 0 || i == n.Length - 1 || !IsLetter(n[i - 1]) || !IsLetter(n[i + 1]))
                        return false;
                    continue;
                }

                return false; // أرقام (إنجليزية أو عربية) أو رموز أو إيموجي
            }

            return letters >= 2;
        }
    }
}