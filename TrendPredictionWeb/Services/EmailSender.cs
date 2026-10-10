using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace TrendPredictionWeb.Services
{
    public interface IAppEmailSender
    {
        Task SendAsync(string to, string subject, string htmlBody);
    }

    public class SmtpEmailSender : IAppEmailSender
    {
        private readonly IConfiguration _config;
        private readonly ILogger<SmtpEmailSender> _logger;

        public SmtpEmailSender(IConfiguration config, ILogger<SmtpEmailSender> logger)
        {
            _config = config;
            _logger = logger;
        }

        public async Task SendAsync(string to, string subject, string htmlBody)
        {
            var host = _config["Smtp:Host"];
            var portStr = _config["Smtp:Port"];
            var userName = _config["Smtp:UserName"];
            var password = _config["Smtp:Password"];
            var fromName = _config["Smtp:FromName"] ?? "Marketing Trend Prediction";

            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(userName) || string.IsNullOrEmpty(password))
            {
                _logger.LogWarning("⚠️ SMTP settings are incomplete. Falling back to console log.");
                _logger.LogInformation("\n--------------------------------------------------\n" +
                                       "📧 [FALLBACK SIMULATOR] To: {To}\n" +
                                       "Subject: {Subject}\n" +
                                       "Body:\n{Body}\n" +
                                       "--------------------------------------------------",
                                       to, subject, htmlBody);
                return;
            }

            try
            {
                using var client = new SmtpClient(host, int.Parse(portStr ?? "587"))
                {
                    Credentials = new NetworkCredential(userName, password),
                    EnableSsl = true
                };

                using var mailMessage = new MailMessage
                {
                    From = new MailAddress(userName, fromName),
                    Subject = subject,
                    Body = htmlBody,
                    IsBodyHtml = true
                };

                mailMessage.To.Add(to);

                await client.SendMailAsync(mailMessage);
                _logger.LogInformation("✅ Email successfully sent to {To} via Gmail SMTP.", to);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to send real email to {To} via SMTP.", to);
                throw; 
            }
        }
    }
}