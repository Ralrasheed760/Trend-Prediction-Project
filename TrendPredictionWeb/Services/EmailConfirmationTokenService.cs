using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;

namespace TrendPredictionWeb.Services;

public class EmailConfirmationTokenService
{
    private readonly ITimeLimitedDataProtector _protector;
    private readonly TimeSpan _lifetime;

    public EmailConfirmationTokenService(IDataProtectionProvider provider, IConfiguration config)
    {
        _protector = provider.CreateProtector("EmailConfirmation.v1").ToTimeLimitedDataProtector();
        _lifetime = TimeSpan.FromHours(config.GetValue("EmailConfirmation:TokenLifetimeHours", 24.0));
    }

    public double LifetimeHours => _lifetime.TotalHours;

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
}