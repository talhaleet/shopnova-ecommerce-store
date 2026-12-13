using Microsoft.AspNetCore.Identity.UI.Services;
using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using System.Threading.Tasks;

namespace Trendora.Services
{
    public interface IRichEmailSender : IEmailSender
    {
        Task SendEmailWithInlineImagesAsync(string email, string subject, string htmlMessage, Dictionary<string, string> cidToFilePath);
    }

    public class RealEmailSender : IRichEmailSender
    {
        private readonly ISiteSettingsService _siteSettingsService;
        private readonly ILogger<RealEmailSender> _logger;

        public RealEmailSender(ISiteSettingsService siteSettingsService, ILogger<RealEmailSender> logger)
        {
            _siteSettingsService = siteSettingsService;
            _logger = logger;
        }

        public Task SendEmailAsync(string email, string subject, string htmlMessage)
        {
            return SendEmailWithInlineImagesAsync(email, subject, htmlMessage, new Dictionary<string, string>());
        }

        public async Task SendEmailWithInlineImagesAsync(
            string email,
            string subject,
            string htmlMessage,
            Dictionary<string, string> cidToFilePath)
        {
            try
            {
                var settings = _siteSettingsService.GetSettings();

                var fromEmail = !string.IsNullOrWhiteSpace(settings.SmtpEmail)
                    ? settings.SmtpEmail.Trim()
                    : "noreply@ecommercestore.com";
                var fromName = $"{settings.BrandName} Support";
                var password = (settings.SmtpPassword ?? string.Empty).Replace(" ", "");

                using var mail = new MailMessage
                {
                    From = new MailAddress(fromEmail, fromName),
                    Subject = subject,
                    IsBodyHtml = true
                };
                mail.To.Add(email);

                if (cidToFilePath != null && cidToFilePath.Count > 0)
                {
                    var htmlView = AlternateView.CreateAlternateViewFromString(htmlMessage, Encoding.UTF8, MediaTypeNames.Text.Html);
                    foreach (var kvp in cidToFilePath)
                    {
                        if (!File.Exists(kvp.Value)) continue;

                        var ext = Path.GetExtension(kvp.Value).ToLowerInvariant();
                        var mediaType = ext switch
                        {
                            ".png" => "image/png",
                            ".gif" => "image/gif",
                            ".webp" => "image/webp",
                            _ => "image/jpeg"
                        };

                        var resource = new LinkedResource(kvp.Value, mediaType)
                        {
                            ContentId = kvp.Key,
                            TransferEncoding = TransferEncoding.Base64
                        };
                        resource.ContentType.Name = Path.GetFileName(kvp.Value);
                        htmlView.LinkedResources.Add(resource);
                    }
                    mail.AlternateViews.Add(htmlView);
                }
                else
                {
                    mail.Body = htmlMessage;
                }

                using var smtpClient = new SmtpClient(settings.SmtpHost)
                {
                    Port = settings.SmtpPort > 0 ? settings.SmtpPort : 587,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false,
                    Credentials = new NetworkCredential(fromEmail, password),
                    EnableSsl = settings.SmtpEnableSsl
                };

                await smtpClient.SendMailAsync(mail);

                _logger.LogInformation("Email sent successfully to {Email}", email);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to send email to {Email}", email);
                throw;
            }
        }
    }
}
