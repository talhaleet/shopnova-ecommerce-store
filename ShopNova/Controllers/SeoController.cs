using System.Text;
using System.Xml.Linq;
using Microsoft.AspNetCore.Mvc;
using Trendora.Models.Interfaces;

namespace Trendora.Controllers
{
    public class SeoController : Controller
    {
        private readonly ICategoryRepository _categoryRepository;

        public SeoController(ICategoryRepository categoryRepository)
        {
            _categoryRepository = categoryRepository;
        }

        [HttpGet("/sitemap.xml")]
        [ResponseCache(Duration = 3600)]
        public IActionResult Sitemap()
        {
            var baseUrl = $"{Request.Scheme}://{Request.Host}";
            XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
            var today = DateTime.UtcNow.ToString("yyyy-MM-dd");

            var urls = new List<XElement>
            {
                BuildUrl(ns, $"{baseUrl}/", today, "daily", "1.0"),
                BuildUrl(ns, $"{baseUrl}/Explore", today, "daily", "0.9"),
                BuildUrl(ns, $"{baseUrl}/NewArrivals", today, "daily", "0.9"),
                BuildUrl(ns, $"{baseUrl}/Sale", today, "daily", "0.9"),
                BuildUrl(ns, $"{baseUrl}/Contact", today, "monthly", "0.6"),
                BuildUrl(ns, $"{baseUrl}/Pages/Faq", today, "monthly", "0.5"),
                BuildUrl(ns, $"{baseUrl}/Pages/ShippingReturns", today, "monthly", "0.5"),
                BuildUrl(ns, $"{baseUrl}/Pages/StoreGuide", today, "monthly", "0.5"),
                BuildUrl(ns, $"{baseUrl}/Pages/PrivacyPolicy", today, "yearly", "0.4"),
                BuildUrl(ns, $"{baseUrl}/Pages/TermsOfService", today, "yearly", "0.4")
            };

            try
            {
                var categories = _categoryRepository.GetActiveCategories();
                if (categories != null)
                {
                    foreach (var cat in categories)
                    {
                        if (!string.IsNullOrWhiteSpace(cat.Name))
                        {
                            var catUrl = $"{baseUrl}/Explore?category={Uri.EscapeDataString(cat.Name)}";
                            urls.Add(BuildUrl(ns, catUrl, today, "weekly", "0.8"));
                        }
                    }
                }
            }
            catch
            {
                // Keep static store URLs even if DB query fails
            }

            var doc = new XDocument(
                new XDeclaration("1.0", "utf-8", "yes"),
                new XElement(ns + "urlset", urls)
            );

            return Content(doc.ToString(), "application/xml", Encoding.UTF8);
        }

        private static XElement BuildUrl(XNamespace ns, string loc, string lastmod, string changefreq, string priority)
        {
            return new XElement(ns + "url",
                new XElement(ns + "loc", loc),
                new XElement(ns + "lastmod", lastmod),
                new XElement(ns + "changefreq", changefreq),
                new XElement(ns + "priority", priority));
        }
    }
}
