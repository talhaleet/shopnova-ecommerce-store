using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Trendora.Services;

namespace Trendora.Controllers
{
    [AllowAnonymous]
    public class PagesController : Controller
    {
        private readonly ISiteSettingsService _siteSettingsService;

        public PagesController(ISiteSettingsService siteSettingsService)
        {
            _siteSettingsService = siteSettingsService;
        }

        [HttpGet("/Pages/Faq")]
        public IActionResult Faq()
        {
            var s = _siteSettingsService.GetSettings();
            return RenderStaticPage("Frequently Asked Questions", "Find quick answers to common questions about shopping with us.", s.FaqContent, "fa-question-circle");
        }

        [HttpGet("/Pages/ShippingReturns")]
        public IActionResult ShippingReturns()
        {
            var s = _siteSettingsService.GetSettings();
            return RenderStaticPage("Shipping & Returns", "Everything you need to know about delivery timelines and returns.", s.ShippingReturnsContent, "fa-truck");
        }

        [HttpGet("/Pages/StoreGuide")]
        public IActionResult StoreGuide()
        {
            var s = _siteSettingsService.GetSettings();
            return RenderStaticPage("Store Guide", "A simple step-by-step guide to browsing, ordering, and tracking.", s.StoreGuideContent, "fa-book-open");
        }

        [HttpGet("/Pages/PrivacyPolicy")]
        public IActionResult PrivacyPolicy()
        {
            var s = _siteSettingsService.GetSettings();
            return RenderStaticPage("Privacy Policy", "How we collect, use, and protect your personal information.", s.PrivacyPolicyContent, "fa-shield-alt");
        }

        [HttpGet("/Pages/TermsOfService")]
        public IActionResult TermsOfService()
        {
            var s = _siteSettingsService.GetSettings();
            return RenderStaticPage("Terms of Service", "The terms and conditions for using our store and placing orders.", s.TermsOfServiceContent, "fa-file-contract");
        }

        private IActionResult RenderStaticPage(string title, string subtitle, string content, string icon)
        {
            ViewData["Title"] = title;
            ViewData["MetaDescription"] = subtitle;
            ViewBag.PageTitle = title;
            ViewBag.PageSubtitle = subtitle;
            ViewBag.PageContent = content ?? string.Empty;
            ViewBag.PageIcon = icon;
            return View("~/Views/Pages/StaticPage.cshtml");
        }
    }
}
