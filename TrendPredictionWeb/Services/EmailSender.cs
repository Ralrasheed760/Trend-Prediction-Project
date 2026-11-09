using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using MimeKit;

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
            var host = "smtp.gmail.com";
            int port = 465;
            var userName = "ShadwAlyahya4@gmail.com";
            var password = "icuhzqfedskfxezs"; 
            var fromName = "Bawadar";

            _logger.LogInformation("🔍 Hardcoded SMTP Test -> User: '{User}' | Password Length: {Len}", userName, password.Length);

            try
            {
                var message = new MimeMessage();
                message.From.Add(new MailboxAddress(fromName, userName));
                message.To.Add(MailboxAddress.Parse(to));
                message.Subject = subject;

                var builder = new BodyBuilder { HtmlBody = htmlBody };
                message.Body = builder.ToMessageBody();

                using var client = new SmtpClient();

                await client.ConnectAsync(host, port, SecureSocketOptions.SslOnConnect);
                await client.AuthenticateAsync(userName, password);
                await client.SendAsync(message);
                await client.DisconnectAsync(true);

                _logger.LogInformation("✅ Email successfully sent to {To} via MailKit (Hardcoded).", to);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Failed to send real email to {To} via MailKit.", to);
                throw;
            }
        }
    }
}