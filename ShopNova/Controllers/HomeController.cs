using Microsoft.AspNetCore.Mvc;
using Trendora.Models;
using Trendora.Models.Interfaces;
using Trendora.Models.ViewModels;
using Trendora.Services;


namespace Trendora_Frontend.Controllers
{

    public class HomeController : Controller
    {

        private readonly IProductRepository _productRepository;
        private readonly ICategoryRepository _categoryRepository;
        private readonly ISiteSettingsService _siteSettingsService;

        public HomeController(
            IProductRepository productRepository,
            ICategoryRepository categoryRepository,
            ISiteSettingsService siteSettingsService)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _siteSettingsService = siteSettingsService;
        }

        public IActionResult Index()
        {
            try
            {
                var siteSettings = _siteSettingsService.GetSettings();
                var featuredIds = siteSettings.FeaturedProductIds ?? new List<int>();
                var trendingIds = siteSettings.TrendingProductIds ?? new List<int>();
                var allProducts = (featuredIds.Any() || trendingIds.Any())
                    ? (_productRepository.GetAllProducts()?.ToList() ?? new List<Product>())
                    : new List<Product>();

                List<Product> featuredProducts = featuredIds.Any()
                    ? featuredIds
                        .Select(id => allProducts.FirstOrDefault(p => p.ProductId == id))
                        .Where(p => p != null)
                        .Cast<Product>()
                        .Take(4)
                        .ToList()
                    : (_productRepository.GetFeaturedProducts()?.Take(4).ToList() ?? new List<Product>());

                List<Product> trendingProducts = trendingIds.Any()
                    ? trendingIds
                        .Select(id => allProducts.FirstOrDefault(p => p.ProductId == id))
                        .Where(p => p != null)
                        .Cast<Product>()
                        .Take(4)
                        .ToList()
                    : (_productRepository.GetTrendingProducts()?.Take(4).ToList() ?? new List<Product>());

                var model = new HomeViewModel
                {
                    FeaturedProducts = featuredProducts,
                    TrendingProducts = trendingProducts,
                    AllCategories = _categoryRepository.GetActiveCategories()?.ToList() ?? new List<Category>()
                };

                return View(model);
            }
            catch (Exception ex)
            {
                Logger.LogExpception(ex);

                return View(new HomeViewModel
                {
                    FeaturedProducts = new List<Product>(),
                    TrendingProducts = new List<Product>(),
                    AllCategories = new List<Category>()
                });
            }
        }
    }
}
