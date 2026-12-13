#nullable disable

using System;
using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.Logging;
using Trendora.Models;
using Trendora.Services;

namespace Trendora.Areas.Identity.Pages.Account
{
    public class ForgotPasswordModel : PageModel
    {
        private const string SessionEmailKey = "ForgotPwd_Email";
        private const string SessionOtpKey = "ForgotPwd_Otp";
        private const string SessionExpiryKey = "ForgotPwd_Expiry";
        private const string SessionVerifiedKey = "ForgotPwd_Verified";

        private readonly UserManager<Customer> _userManager;
        private readonly IEmailSender _emailSender;
        private readonly ILogger<ForgotPasswordModel> _logger;
        private readonly ISiteSettingsService _siteSettingsService;

        public ForgotPasswordModel(
            UserManager<Customer> userManager,
            IEmailSender emailSender,
            ILogger<ForgotPasswordModel> logger,
            ISiteSettingsService siteSettingsService)
        {
            _userManager = userManager;
            _emailSender = emailSender;
            _logger = logger;
            _siteSettingsService = siteSettingsService;
        }

        public int Step { get; set; } = 1;

        public string StatusMessage { get; set; }

        [BindProperty]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        public string Email { get; set; }

        [BindProperty]
        public string OtpCode { get; set; }

        [BindProperty]
        [DataType(DataType.Password)]
        public string NewPassword { get; set; }

        [BindProperty]
        [DataType(DataType.Password)]
        public string ConfirmPassword { get; set; }

        public void OnGet(bool reset = false)
        {
            if (reset)
            {
                ClearOtpSession();
            }

            Step = 1;
        }

        public async Task<IActionResult> OnPostSendOtpAsync()
        {
            Step = 1;

            if (string.IsNullOrWhiteSpace(Email) || !new EmailAddressAttribute().IsValid(Email.Trim()))
            {
                ModelState.AddModelError(nameof(Email), "Please enter a valid email address.");
                return Page();
            }

            var trimmedEmail = Email.Trim();
            var user = await _userManager.FindByEmailAsync(trimmedEmail);
            if (user == null)
            {
                ModelState.AddModelError(string.Empty, "No account found with this email address.");
                return Page();
            }

            var otp = GenerateFiveDigitOtp();
            if (!await SendOtpEmailAsync(trimmedEmail, otp))
            {
                ModelState.AddModelError(string.Empty, "We couldn't send the verification email right now. Please try again shortly.");
                return Page();
            }

            SaveOtpSession(trimmedEmail, otp);
            Email = trimmedEmail;
            Step = 2;
            StatusMessage = "A 5-digit verification code has been sent to your email.";
            return Page();
        }

        public async Task<IActionResult> OnPostResendOtpAsync()
        {
            var storedEmail = HttpContext.Session.GetString(SessionEmailKey);
            if (string.IsNullOrWhiteSpace(storedEmail))
            {
                ModelState.AddModelError(string.Empty, "Your session has expired. Please enter your email again.");
                Step = 1;
                return Page();
            }

            var otp = GenerateFiveDigitOtp();
            if (!await SendOtpEmailAsync(storedEmail, otp))
            {
                ModelState.AddModelError(string.Empty, "Failed to resend verification code. Please try again.");
                Email = storedEmail;
                Step = 2;
                return Page();
            }

            SaveOtpSession(storedEmail, otp);
            Email = storedEmail;
            Step = 2;
            StatusMessage = "A new 5-digit verification code has been sent to your email.";
            return Page();
        }

        public IActionResult OnPostVerifyOtpAsync()
        {
            var storedEmail = HttpContext.Session.GetString(SessionEmailKey);
            var storedOtp = HttpContext.Session.GetString(SessionOtpKey);
            var storedExpiry = HttpContext.Session.GetString(SessionExpiryKey);

            if (string.IsNullOrWhiteSpace(storedEmail) || string.IsNullOrWhiteSpace(storedOtp) || string.IsNullOrWhiteSpace(storedExpiry))
            {
                ModelState.AddModelError(string.Empty, "Your verification session has expired. Please enter your email again.");
                Step = 1;
                return Page();
            }

            Email = storedEmail;

            if (!long.TryParse(storedExpiry, out var expiryTicks) || DateTime.UtcNow.Ticks > expiryTicks)
            {
                ModelState.AddModelError(string.Empty, "This verification code has expired. Please click Resend to get a new 5-digit code.");
                Step = 2;
                return Page();
            }

            var enteredOtp = (OtpCode ?? string.Empty).Trim();
            if (enteredOtp.Length != 5 || !string.Equals(enteredOtp, storedOtp, StringComparison.Ordinal))
            {
                ModelState.AddModelError(string.Empty, "Invalid 5-digit verification code. Please check your email and try again.");
                Step = 2;
                return Page();
            }

            HttpContext.Session.SetString(SessionVerifiedKey, "true");
            Step = 3;
            StatusMessage = "Email verified! You can now set a new password.";
            return Page();
        }

        public async Task<IActionResult> OnPostResetPasswordAsync()
        {
            var storedEmail = HttpContext.Session.GetString(SessionEmailKey);
            var verified = HttpContext.Session.GetString(SessionVerifiedKey);

            if (string.IsNullOrWhiteSpace(storedEmail) || verified != "true")
            {
                ModelState.AddModelError(string.Empty, "Please verify your 5-digit OTP code before resetting your password.");
                Step = 1;
                return Page();
            }

            Email = storedEmail;
            Step = 3;

            if (string.IsNullOrWhiteSpace(NewPassword) || NewPassword.Length < 6)
            {
                ModelState.AddModelError(nameof(NewPassword), "Password must be at least 6 characters long.");
                return Page();
            }

            if (NewPassword != ConfirmPassword)
            {
                ModelState.AddModelError(nameof(ConfirmPassword), "The password and confirmation password do not match.");
                return Page();
            }

            var user = await _userManager.FindByEmailAsync(storedEmail);
            if (user == null)
            {
                ClearOtpSession();
                ModelState.AddModelError(string.Empty, "Account not found. Please try again.");
                Step = 1;
                return Page();
            }

            var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
            var result = await _userManager.ResetPasswordAsync(user, resetToken, NewPassword);

            if (result.Succeeded)
            {
                ClearOtpSession();
                Step = 4;
                return Page();
            }

            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return Page();
        }

        private static string GenerateFiveDigitOtp()
        {
            return RandomNumberGenerator.GetInt32(10000, 100000).ToString();
        }

        private void SaveOtpSession(string email, string otp)
        {
            HttpContext.Session.SetString(SessionEmailKey, email);
            HttpContext.Session.SetString(SessionOtpKey, otp);
            HttpContext.Session.SetString(SessionExpiryKey, DateTime.UtcNow.AddMinutes(10).Ticks.ToString());
            HttpContext.Session.SetString(SessionVerifiedKey, "false");
        }

        private void ClearOtpSession()
        {
            HttpContext.Session.Remove(SessionEmailKey);
            HttpContext.Session.Remove(SessionOtpKey);
            HttpContext.Session.Remove(SessionExpiryKey);
            HttpContext.Session.Remove(SessionVerifiedKey);
        }

        private async Task<bool> SendOtpEmailAsync(string email, string otp)
        {
            try
            {
                var brandName = _siteSettingsService.GetSettings().BrandName;
                var subject = $"{brandName} - Password Reset Verification Code";
                var htmlBody = $@"
                    <div style='font-family: Arial, sans-serif; max-width: 520px; margin: 0 auto; padding: 24px; border: 1px solid #e5e7eb; border-radius: 10px;'>
                        <h2 style='color: #0d6efd; margin-top: 0;'>{brandName} Password Reset</h2>
                        <p>Use the 5-digit verification code below to reset your password:</p>
                        <div style='font-size: 32px; font-weight: bold; letter-spacing: 8px; text-align: center; padding: 16px; background: #f8f9fa; border-radius: 8px; margin: 20px 0; color: #212529;'>
                            {otp}
                        </div>
                        <p style='color: #6c757d; font-size: 14px;'>This code will expire in 10 minutes. If you did not request a password reset, you can safely ignore this email.</p>
                    </div>";

                await _emailSender.SendEmailAsync(email, subject, htmlBody);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending password reset OTP email to {Email}", email);
                return false;
            }
        }
    }
}
