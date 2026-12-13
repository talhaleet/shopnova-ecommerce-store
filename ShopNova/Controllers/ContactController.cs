using System.Text.Encodings.Web;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Trendora.Models.ViewModels;
using Trendora.Services;

namespace Trendora.Controllers
{
    public class ContactController : Controller
    {
        private readonly IEmailSender _emailSender;
        private readonly ISiteSettingsService _siteSettingsService;

        public ContactController(IEmailSender emailSender, ISiteSettingsService siteSettingsService)
        {
            _emailSender = emailSender;
            _siteSettingsService = siteSettingsService;
        }

        public IActionResult Index()
        {
            return View(new ContactViewModel());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Index(ContactViewModel model)
        {
            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                var siteSettings = _siteSettingsService.GetSettings();
                var brandName = HtmlEncoder.Default.Encode(siteSettings.BrandName);
                var supportEmail = !string.IsNullOrWhiteSpace(siteSettings.SupportEmail)
                    ? siteSettings.SupportEmail.Trim()
                    : siteSettings.SmtpEmail?.Trim();

                if (string.IsNullOrWhiteSpace(supportEmail))
                {
                    ModelState.AddModelError("", "Support email is not configured yet. Please contact the store administrator.");
                    return View(model);
                }

                var safeFirst = HtmlEncoder.Default.Encode(model.FirstName ?? "");
                var safeLast = HtmlEncoder.Default.Encode(model.LastName ?? "");
                var safeFullName = $"{safeFirst} {safeLast}".Trim();
                var safeEmail = HtmlEncoder.Default.Encode(model.Email ?? "");
                var safePhone = HtmlEncoder.Default.Encode(string.IsNullOrWhiteSpace(model.Phone) ? "Not provided" : model.Phone);
                var subjectText = HtmlEncoder.Default.Encode(GetSubjectText(model.Subject));
                var safeMessage = HtmlEncoder.Default.Encode(model.Message ?? "").Replace("\r\n", "<br>").Replace("\n", "<br>");

                // 1. Email to Support Team / Admin
                var supportSubject = $"[{siteSettings.BrandName} Support] {GetSubjectText(model.Subject)} — {model.FirstName} {model.LastName}";
                var supportHtml = $@"
                <div style='font-family: Arial, Helvetica, sans-serif; max-width: 600px; margin: 0 auto; border: 1px solid #e5e7eb; border-radius: 10px; overflow: hidden; background: #ffffff;'>
                    <div style='background: #111827; color: #ffffff; padding: 20px 24px;'>
                        <h2 style='margin: 0; font-size: 18px;'>New Support Query Received</h2>
                        <p style='margin: 6px 0 0; font-size: 12px; color: #d1d5db;'>{brandName} Contact Form &bull; {DateTime.Now:MMM dd, yyyy hh:mm tt}</p>
                    </div>
                    <div style='padding: 24px; color: #1f2937; font-size: 14px;'>
                        <table style='width: 100%; border-collapse: collapse; margin-bottom: 18px; background: #f9fafb;'>
                            <tr>
                                <td style='padding: 8px 12px; color: #6b7280; width: 120px;'><strong>Customer:</strong></td>
                                <td style='padding: 8px 12px;'>{safeFullName}</td>
                            </tr>
                            <tr>
                                <td style='padding: 8px 12px; color: #6b7280;'><strong>Email:</strong></td>
                                <td style='padding: 8px 12px;'><a href='mailto:{safeEmail}' style='color:#0d6efd;'>{safeEmail}</a></td>
                            </tr>
                            <tr>
                                <td style='padding: 8px 12px; color: #6b7280;'><strong>Phone:</strong></td>
                                <td style='padding: 8px 12px;'>{safePhone}</td>
                            </tr>
                            <tr>
                                <td style='padding: 8px 12px; color: #6b7280;'><strong>Subject:</strong></td>
                                <td style='padding: 8px 12px;'>{subjectText}</td>
                            </tr>
                        </table>
                        <h3 style='margin: 0 0 8px; font-size: 15px;'>Message:</h3>
                        <div style='background: #f3f4f6; padding: 14px 16px; border-left: 4px solid #111827; border-radius: 4px; line-height: 1.6;'>
                            {safeMessage}
                        </div>
                    </div>
                </div>";

                await _emailSender.SendEmailAsync(supportEmail, supportSubject, supportHtml);

                // Also notify SmtpEmail if different from SupportEmail so the team inbox never misses it
                if (!string.IsNullOrWhiteSpace(siteSettings.SmtpEmail) &&
                    !string.Equals(siteSettings.SmtpEmail.Trim(), supportEmail, StringComparison.OrdinalIgnoreCase))
                {
                    await _emailSender.SendEmailAsync(siteSettings.SmtpEmail.Trim(), supportSubject, supportHtml);
                }

                // 2. Auto-Reply Confirmation Email to Customer
                var faqUrl = Url.Action("Faq", "Pages", null, Request.Scheme) ?? "/Pages/Faq";
                var exploreUrl = Url.Action("Index", "Explore", null, Request.Scheme) ?? "/Explore";
                var autoReplySubject = $"We Received Your Message — {siteSettings.BrandName} Support";
                var autoReplyHtml = $@"
                <div style='font-family: Arial, Helvetica, sans-serif; max-width: 580px; margin: 0 auto; border: 1px solid #e5e7eb; border-radius: 10px; overflow: hidden; background: #ffffff;'>
                    <div style='background: #111827; color: #ffffff; padding: 22px 24px; text-align: center;'>
                        <h2 style='margin: 0; letter-spacing: 3px;'>{brandName.ToUpperInvariant()}</h2>
                    </div>
                    <div style='padding: 26px 24px; color: #1f2937; font-size: 14px; line-height: 1.6;'>
                        <h3 style='margin: 0 0 10px; color: #111827;'>Thank You for Reaching Out!</h3>
                        <p>Hi <strong>{safeFirst}</strong>,</p>
                        <p>We have received your message regarding <strong>{subjectText}</strong>. Our support team is reviewing your query and will get back to you within <strong>24 hours</strong>.</p>
                        <div style='background: #f9fafb; border: 1px solid #e5e7eb; border-radius: 8px; padding: 14px 16px; margin: 16px 0;'>
                            <strong>Reference Details:</strong><br />
                            &bull; Subject: {subjectText}<br />
                            &bull; Submitted: {DateTime.Now:MMMM dd, yyyy hh:mm tt}
                        </div>
                        <p style='margin: 16px 0;'>
                            In the meantime, you can check our <a href='{HtmlEncoder.Default.Encode(faqUrl)}' style='color:#0d6efd;'>FAQ page</a> or continue browsing our <a href='{HtmlEncoder.Default.Encode(exploreUrl)}' style='color:#0d6efd;'>Store</a>.
                        </p>
                        <p style='margin: 20px 0 0;'>Best regards,<br /><strong>{brandName} Support Team</strong></p>
                    </div>
                    <div style='background: #f9fafb; border-top: 1px solid #e5e7eb; padding: 12px 24px; text-align: center; font-size: 12px; color: #6b7280;'>
                        &copy; {DateTime.UtcNow.Year} {brandName}. All rights reserved.
                    </div>
                </div>";

                await _emailSender.SendEmailAsync(model.Email.Trim(), autoReplySubject, autoReplyHtml);

                TempData["SuccessMessage"] = "Thank you for contacting us! We've sent a confirmation to your email and our team will resolve your query shortly.";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                ModelState.AddModelError("", $"We couldn't send your message right now. Please try again later. ({ex.Message})");
                return View(model);
            }
        }

        private string GetSubjectText(string subjectCode)
        {
            return subjectCode switch
            {
                "general" => "General Inquiry",
                "product" => "Product Question",
                "order" => "Order Issue",
                "return" => "Return & Exchange",
                "shipping" => "Shipping Information",
                "feedback" => "Feedback",
                "other" => "Other",
                _ => subjectCode ?? "General Inquiry"
            };
        }
    }
}
