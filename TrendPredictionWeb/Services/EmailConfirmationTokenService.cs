using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace TrendPredictionWeb.Services;

public class EmailConfirmationTokenService
{
    private readonly ITimeLimitedDataProtector _protector;
    private readonly TimeSpan _lifetime;

    private readonly ITimeLimitedDataProtector _resetProtector;
    private readonly TimeSpan _resetLifetime;

    // رموز تأكيد تغيير البريد: غرض مستقل
    private readonly ITimeLimitedDataProtector _emailChangeProtector;
    private readonly TimeSpan _emailChangeLifetime;

    public EmailConfirmationTokenService(IDataProtectionProvider provider, IConfiguration config)
    {
        _protector = provider.CreateProtector("EmailConfirmation.v1").ToTimeLimitedDataProtector();
        _lifetime = TimeSpan.FromHours(config.GetValue("EmailConfirmation:TokenLifetimeHours", 24.0));

        _resetProtector = provider.CreateProtector("PasswordReset.v1").ToTimeLimitedDataProtector();
        _resetLifetime = TimeSpan.FromHours(config.GetValue("PasswordReset:TokenLifetimeHours", 1.0));

        _emailChangeProtector = provider.CreateProtector("EmailChange.v1").ToTimeLimitedDataProtector();
        _emailChangeLifetime = TimeSpan.FromHours(config.GetValue("EmailChange:TokenLifetimeHours", 24.0));
    }

    public double LifetimeHours => _lifetime.TotalHours;
    public double ResetLifetimeHours => _resetLifetime.TotalHours;

    public string Create(int userId, string email)
    {
        var protectedText = _protector.Protect($"{userId}|{email}", _lifetime);
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(protectedText));
    }

    public bool TryRead(string token, out int userId, out string email)
    {
        userId = 0;
        email = "";
        try
        {
            var protectedText = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
            var payload = _protector.Unprotect(protectedText);   // يرمي استثناء لو انتهت صلاحيته أو تم التلاعب به
            var parts = payload.Split('|', 2);
            if (parts.Length != 2 || !int.TryParse(parts[0], out userId)) return false;
            email = parts[1];
            return true;
        }
        catch
        {
            return false;
        }
    }


    private static string StampOf(string passwordHash)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(passwordHash ?? ""));
        return Convert.ToHexString(bytes, 0, 16);
    }

    public string CreateReset(int userId, string email, string passwordHash)
    {
        var payload = $"{userId}|{email}|{StampOf(passwordHash)}";
        var protectedText = _resetProtector.Protect(payload, _resetLifetime);
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(protectedText));
    }

    public bool TryReadReset(string token, out int userId, out string email, out string stamp)
    {
        userId = 0;
        email = "";
        stamp = "";
        try
        {
            var protectedText = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
            var payload = _resetProtector.Unprotect(protectedText);

            var first = payload.IndexOf('|');
            var last = payload.LastIndexOf('|');
            if (first <= 0 || last <= first) return false;

            if (!int.TryParse(payload.AsSpan(0, first), out userId)) return false;
            email = payload.Substring(first + 1, last - first - 1);
            stamp = payload.Substring(last + 1);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool MatchesStamp(string passwordHash, string stamp)
    {
        var expected = Encoding.UTF8.GetBytes(StampOf(passwordHash));
        var actual = Encoding.UTF8.GetBytes(stamp ?? "");
        return CryptographicOperations.FixedTimeEquals(expected, actual);
    }

    public double EmailChangeLifetimeHours => _emailChangeLifetime.TotalHours;

    public string CreateEmailChange(int userId, string currentEmail, string newEmail)
    {
        var payload = $"{userId}\n{currentEmail}\n{newEmail}";
        var protectedText = _emailChangeProtector.Protect(payload, _emailChangeLifetime);
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(protectedText));
    }

    public bool TryReadEmailChange(string token, out int userId, out string currentEmail, out string newEmail)
    {
        userId = 0;
        currentEmail = "";
        newEmail = "";
        try
        {
            var protectedText = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(token));
            var payload = _emailChangeProtector.Unprotect(protectedText);
            var parts = payload.Split('\n');
            if (parts.Length != 3 || !int.TryParse(parts[0], out userId)) return false;
            currentEmail = parts[1];
            newEmail = parts[2];
            return true;
        }
        catch
        {
            return false;
        }
    }
}