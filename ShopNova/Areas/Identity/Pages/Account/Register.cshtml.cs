// Licensed to the .NET Foundation under one or more agreements.
// The .NET Foundation licenses this file to you under the MIT license.
#nullable disable

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Trendora.Models;
using Trendora.Services;
namespace Trendora.Areas.Identity.Pages.Account
{
    public class RegisterModel : PageModel
    {
        private readonly SignInManager<Customer> _signInManager;
        private readonly UserManager<Customer> _userManager;
        private readonly IUserStore<Customer> _userStore;
        private readonly IUserEmailStore<Customer> _emailStore;
        private readonly ILogger<RegisterModel> _logger;
        private readonly IEmailSender _emailSender;
        private readonly ISiteSettingsService _siteSettingsService;

        public RegisterModel(
            UserManager<Customer> userManager,
            IUserStore<Customer> userStore,
            SignInManager<Customer> signInManager,
            ILogger<RegisterModel> logger,
            IEmailSender emailSender,
            ISiteSettingsService siteSettingsService)
        {
            _userManager = userManager;
            _userStore = userStore;
            _emailStore = GetEmailStore();
            _signInManager = signInManager;
            _logger = logger;
            _emailSender = emailSender;
            _siteSettingsService = siteSettingsService;
        }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        [BindProperty]
        public InputModel Input { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public string ReturnUrl { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public IList<AuthenticationScheme> ExternalLogins { get; set; }

        /// <summary>
        ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
        ///     directly from your code. This API may change or be removed in future releases.
        /// </summary>
        public class InputModel
        {
            [Required(ErrorMessage = "Full name is required.")]
            [StringLength(100, ErrorMessage = "Full name cannot exceed 100 characters.")]
            [Display(Name = "Full Name")]
            public string FullName { get; set; }

            /// <summary>
            ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
            ///     directly from your code. This API may change or be removed in future releases.
            /// </summary>
            [Required]
            [EmailAddress]
            [Display(Name = "Email")]
            public string Email { get; set; }

            [Required(ErrorMessage = "Phone number is required.")]
            [Phone(ErrorMessage = "Please enter a valid phone number.")]
            [Display(Name = "Phone Number")]
            public string PhoneNumber { get; set; }

            /// <summary>
            ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
            ///     directly from your code. This API may change or be removed in future releases.
            /// </summary>
            [Required]
            [StringLength(100, ErrorMessage = "The {0} must be at least {2} and at max {1} characters long.", MinimumLength = 6)]
            [DataType(DataType.Password)]
            [Display(Name = "Password")]
            public string Password { get; set; }

            /// <summary>
            ///     This API supports the ASP.NET Core Identity default UI infrastructure and is not intended to be used
            ///     directly from your code. This API may change or be removed in future releases.
            /// </summary>
            [DataType(DataType.Password)]
            [Display(Name = "Confirm password")]
            [Compare("Password", ErrorMessage = "The password and confirmation password do not match.")]
            public string ConfirmPassword { get; set; }
        }


        public async Task OnGetAsync(string returnUrl = null)
        {
            ReturnUrl = returnUrl;
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
        }

        public async Task<IActionResult> OnPostAsync(string returnUrl = null)
        {
            returnUrl ??= Url.Content("~/");
            ExternalLogins = (await _signInManager.GetExternalAuthenticationSchemesAsync()).ToList();
            if (ModelState.IsValid)
            {
                var user = CreateUser();
                user.FullName = Input.FullName?.Trim() ?? string.Empty;
                user.PhoneNumber = Input.PhoneNumber?.Trim() ?? string.Empty;
                user.CreatedAt = DateTime.Now;
                user.UpdatedAt = DateTime.Now;

                await _userStore.SetUserNameAsync(user, Input.Email, CancellationToken.None);
                await _emailStore.SetEmailAsync(user, Input.Email, CancellationToken.None);
                var result = await _userManager.CreateAsync(user, Input.Password);

                if (result.Succeeded)
                {
                    _logger.LogInformation("User created a new account with password.");

                    var userId = await _userManager.GetUserIdAsync(user);
                    var code = await _userManager.GenerateEmailConfirmationTokenAsync(user);
                    code = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(code));
                    var callbackUrl = Url.Page(
                        "/Account/ConfirmEmail",
                        pageHandler: null,
                        values: new { area = "Identity", userId = userId, code = code, returnUrl = returnUrl },
                        protocol: Request.Scheme);

                    var siteSettings = _siteSettingsService.GetSettings();
                    var brandName = HtmlEncoder.Default.Encode(siteSettings.BrandName);
                    var brandNameUpper = HtmlEncoder.Default.Encode(siteSettings.BrandName.ToUpperInvariant());
                    var brandTagline = HtmlEncoder.Default.Encode(siteSettings.BrandTagline);

                    var homeUrl = Url.Action("Index", "Home", null, Request.Scheme) ?? "/";
                    var safeHomeUrl = HtmlEncoder.Default.Encode(homeUrl);
                    var safeConfirmUrl = HtmlEncoder.Default.Encode(callbackUrl);
                    var safeEmail = HtmlEncoder.Default.Encode(Input.Email);
                    var safeCustomerName = HtmlEncoder.Default.Encode(string.IsNullOrWhiteSpace(user.FullName) ? Input.Email : user.FullName);

                    var welcomeSubject = $"Welcome to {siteSettings.BrandName} — Your Style Journey Begins!";
                    var welcomeHtml = $@"
<!DOCTYPE html>
<html>
<head>
    <meta charset='utf-8' />
</head>
<body style='margin:0; padding:0; background-color:#f4f5f7; font-family: Arial, Helvetica, sans-serif; color:#1f2937;'>
    <table role='presentation' width='100%' cellspacing='0' cellpadding='0' style='background-color:#f4f5f7; padding:32px 16px;'>
        <tr>
            <td align='center'>
                <table role='presentation' width='600' cellspacing='0' cellpadding='0' style='max-width:600px; width:100%; background-color:#ffffff; border-radius:12px; overflow:hidden; box-shadow:0 4px 16px rgba(0,0,0,0.08);'>
                    <!-- Brand Header -->
                    <tr>
                        <td style='background: linear-gradient(135deg, #111827 0%, #1f2937 100%); padding:36px 32px; text-align:center;'>
                            <h1 style='margin:0; font-size:30px; letter-spacing:4px; color:#ffffff; font-weight:700;'>{brandNameUpper}</h1>
                            <p style='margin:8px 0 0; font-size:13px; letter-spacing:2px; text-transform:uppercase; color:#d1d5db;'>{brandTagline}</p>
                        </td>
                    </tr>
                    <!-- Welcome Body -->
                    <tr>
                        <td style='padding:36px 32px 24px;'>
                            <h2 style='margin:0 0 14px; font-size:22px; color:#111827;'>Welcome to the {brandName} Family!</h2>
                            <p style='margin:0 0 16px; font-size:15px; line-height:1.6; color:#4b5563;'>
                                Hi <strong>{safeCustomerName}</strong>,
                            </p>
                            <p style='margin:0 0 20px; font-size:15px; line-height:1.6; color:#4b5563;'>
                                Thank you for creating your account with <strong>{brandName}</strong>. We're thrilled to have you with us! Your account is all set and ready for you to discover curated fashion, fresh arrivals, and exclusive seasonal offers.
                            </p>
                            <!-- Perks Box -->
                            <table role='presentation' width='100%' cellspacing='0' cellpadding='0' style='background-color:#f9fafb; border:1px solid #e5e7eb; border-radius:8px; margin:20px 0 28px;'>
                                <tr>
                                    <td style='padding:20px 24px;'>
                                        <p style='margin:0 0 12px; font-size:14px; font-weight:700; color:#111827; text-transform:uppercase; letter-spacing:1px;'>What You Can Enjoy:</p>
                                        <ul style='margin:0; padding-left:18px; font-size:14px; line-height:1.8; color:#4b5563;'>
                                            <li><strong>New Arrivals:</strong> Be the first to browse our latest collections.</li>
                                            <li><strong>Exclusive Sales:</strong> Unlock special discounts and member deals.</li>
                                            <li><strong>Seamless Shopping:</strong> Manage your cart, orders, and profile effortlessly.</li>
                                        </ul>
                                    </td>
                                </tr>
                            </table>
                            <!-- CTA Button -->
                            <table role='presentation' width='100%' cellspacing='0' cellpadding='0'>
                                <tr>
                                    <td align='center' style='padding:4px 0 20px;'>
                                        <a href='{safeHomeUrl}' style='display:inline-block; background-color:#0d6efd; color:#ffffff; text-decoration:none; font-size:15px; font-weight:600; padding:14px 32px; border-radius:8px;'>Explore {brandName} Now</a>
                                    </td>
                                </tr>
                            </table>
                            <p style='margin:0; font-size:13px; line-height:1.6; color:#6b7280; text-align:center;'>
                                Want to verify your email address? <a href='{safeConfirmUrl}' style='color:#0d6efd; text-decoration:underline;'>Confirm your email</a>.
                            </p>
                        </td>
                    </tr>
                    <!-- Footer -->
                    <tr>
                        <td style='background-color:#f9fafb; border-top:1px solid #e5e7eb; padding:20px 32px; text-align:center;'>
                            <p style='margin:0 0 6px; font-size:12px; color:#6b7280;'>Need help? Reply to this email or visit our Contact page anytime.</p>
                            <p style='margin:0; font-size:12px; color:#9ca3af;'>&copy; {DateTime.UtcNow.Year} {brandName}. All rights reserved.</p>
                        </td>
                    </tr>
                </table>
            </td>
        </tr>
    </table>
</body>
</html>";

                    try
                    {
                        await _emailSender.SendEmailAsync(Input.Email, welcomeSubject, welcomeHtml);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Account created for {Email}, but welcome email failed to send.", Input.Email);
                        ModelState.AddModelError(string.Empty, "Your account was created, but we couldn't send the welcome email right now. You can still sign in with your new account.");
                        return Page();
                    }

                    if (_userManager.Options.SignIn.RequireConfirmedAccount)
                    {
                        return RedirectToPage("RegisterConfirmation", new { email = Input.Email, returnUrl = returnUrl });
                    }
                    else
                    {
                        await _signInManager.SignInAsync(user, isPersistent: false);
                        return LocalRedirect(returnUrl);
                    }
                }
                foreach (var error in result.Errors)
                {
                    ModelState.AddModelError(string.Empty, error.Description);
                }
            }

            // If we got this far, something failed, redisplay form
            return Page();
        }

        private Customer CreateUser()
        {
            try
            {
                return Activator.CreateInstance<Customer>();
            }
            catch
            {
                throw new InvalidOperationException($"Can't create an instance of '{nameof(Customer)}'. " +
                    $"Ensure that '{nameof(Customer)}' is not an abstract class and has a parameterless constructor, or alternatively " +
                    $"override the register page in /Areas/Identity/Pages/Account/Register.cshtml");
            }
        }

        private IUserEmailStore<Customer> GetEmailStore()
        {
            if (!_userManager.SupportsUserEmail)
            {
                throw new NotSupportedException("The default UI requires a user store with email support.");
            }
            return (IUserEmailStore<Customer>)_userStore;
        }
    }
}
