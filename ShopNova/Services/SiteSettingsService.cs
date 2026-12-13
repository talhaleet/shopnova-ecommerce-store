using System.Text.Json;
using Trendora.Models;

namespace Trendora.Services
{
    public interface ISiteSettingsService
    {
        SiteSettings GetSettings();
        Task SaveSettingsAsync(SiteSettings settings);
    }

    public class SiteSettingsService : ISiteSettingsService
    {
        private readonly string _filePath;
        private readonly IConfiguration _configuration;
        private readonly object _lock = new();
        private SiteSettings? _cached;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            WriteIndented = true
        };

        public SiteSettingsService(IWebHostEnvironment env, IConfiguration configuration)
        {
            _configuration = configuration;
            var dataDir = Path.Combine(env.ContentRootPath, "App_Data");
            Directory.CreateDirectory(dataDir);
            _filePath = Path.Combine(dataDir, "site-settings.json");
        }

        public SiteSettings GetSettings()
        {
            lock (_lock)
            {
                if (_cached != null)
                {
                    return _cached;
                }

                if (File.Exists(_filePath))
                {
                    try
                    {
                        var json = File.ReadAllText(_filePath);
                        var loaded = JsonSerializer.Deserialize<SiteSettings>(json, JsonOptions);
                        if (loaded != null)
                        {
                            ApplyFallbacks(loaded);
                            _cached = loaded;
                            return _cached;
                        }
                    }
                    catch
                    {
                        // Fall through to defaults if file is unreadable
                    }
                }

                var defaults = CreateDefaultsFromConfiguration();
                _cached = defaults;
                PersistToDisk(defaults);
                return _cached;
            }
        }

        public Task SaveSettingsAsync(SiteSettings settings)
        {
            lock (_lock)
            {
                ApplyFallbacks(settings);
                _cached = settings;
                PersistToDisk(settings);
            }
            return Task.CompletedTask;
        }

        private SiteSettings CreateDefaultsFromConfiguration()
        {
            var smtp = _configuration.GetSection("SmtpSettings");
            return new SiteSettings
            {
                SmtpHost = smtp["Host"] ?? "smtp.gmail.com",
                SmtpPort = int.TryParse(smtp["Port"], out var port) ? port : 587,
                SmtpEmail = smtp["Username"] ?? smtp["FromEmail"] ?? string.Empty,
                SmtpPassword = smtp["Password"] ?? string.Empty,
                SmtpEnableSsl = !bool.TryParse(smtp["EnableSsl"], out var ssl) || ssl
            };
        }

        private void ApplyFallbacks(SiteSettings settings)
        {
            var smtp = _configuration.GetSection("SmtpSettings");
            if (string.IsNullOrWhiteSpace(settings.BrandName))
                settings.BrandName = "Ecommerce Store";
            if (string.IsNullOrWhiteSpace(settings.BrandTagline))
                settings.BrandTagline = "Discover Quality Products at Everyday Prices";
            if (string.IsNullOrWhiteSpace(settings.HeroTitle))
                settings.HeroTitle = "Welcome to Our Store";
            if (string.IsNullOrWhiteSpace(settings.HeroButtonText))
                settings.HeroButtonText = "Shop Now";
            if (string.IsNullOrWhiteSpace(settings.CurrencySymbol))
                settings.CurrencySymbol = "Rs";
            if (string.IsNullOrWhiteSpace(settings.DeliveryDaysText))
                settings.DeliveryDaysText = "3–5 business days";
            if (string.IsNullOrWhiteSpace(settings.FacebookUrl))
                settings.FacebookUrl = "#";
            if (string.IsNullOrWhiteSpace(settings.InstagramUrl))
                settings.InstagramUrl = "#";
            if (string.IsNullOrWhiteSpace(settings.TwitterUrl))
                settings.TwitterUrl = "#";
            if (string.IsNullOrWhiteSpace(settings.StoreAddress))
                settings.StoreAddress = "Main Boulevard, Commercial Area\nLahore, Pakistan";
            if (string.IsNullOrWhiteSpace(settings.ContactPhone))
                settings.ContactPhone = "+92 300 1234567";
            if (string.IsNullOrWhiteSpace(settings.ContactPhoneHours))
                settings.ContactPhoneHours = "Mon–Sat: 9:00 AM – 8:00 PM";
            if (string.IsNullOrWhiteSpace(settings.BusinessHours))
                settings.BusinessHours = "Monday - Friday: 9:00 AM - 8:00 PM\nSaturday: 10:00 AM - 6:00 PM\nSunday: Closed";
            var defaultModel = new SiteSettings();
            if (string.IsNullOrWhiteSpace(settings.FaqContent))
                settings.FaqContent = defaultModel.FaqContent;
            if (string.IsNullOrWhiteSpace(settings.ShippingReturnsContent))
                settings.ShippingReturnsContent = defaultModel.ShippingReturnsContent;
            if (string.IsNullOrWhiteSpace(settings.StoreGuideContent))
                settings.StoreGuideContent = defaultModel.StoreGuideContent;
            if (string.IsNullOrWhiteSpace(settings.PrivacyPolicyContent))
                settings.PrivacyPolicyContent = defaultModel.PrivacyPolicyContent;
            if (string.IsNullOrWhiteSpace(settings.TermsOfServiceContent))
                settings.TermsOfServiceContent = defaultModel.TermsOfServiceContent;
            if (settings.ShippingCost < 0)
                settings.ShippingCost = 0;
            if (settings.TaxPercentage < 0)
                settings.TaxPercentage = 0;
            if (string.IsNullOrWhiteSpace(settings.SmtpHost))
                settings.SmtpHost = smtp["Host"] ?? "smtp.gmail.com";
            if (settings.SmtpPort <= 0)
                settings.SmtpPort = int.TryParse(smtp["Port"], out var port) ? port : 587;
            if (string.IsNullOrWhiteSpace(settings.SmtpEmail))
                settings.SmtpEmail = smtp["Username"] ?? smtp["FromEmail"] ?? string.Empty;
            if (string.IsNullOrWhiteSpace(settings.SmtpPassword))
                settings.SmtpPassword = smtp["Password"] ?? string.Empty;
            if (string.IsNullOrWhiteSpace(settings.BackgroundImageUrl))
                settings.BackgroundImageUrl = "https://images.unsplash.com/photo-1441986300917-64674bd600d8?ixlib=rb-4.0.3&auto=format&fit=crop&w=1950&q=80";
            if (string.IsNullOrWhiteSpace(settings.SaleVideoUrl))
                settings.SaleVideoUrl = "/LocalAssets/vid.mp4";
            if (settings.SaleEndDate == default)
                settings.SaleEndDate = DateTime.Now.AddDays(7);
        }

        private void PersistToDisk(SiteSettings settings)
        {
            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_filePath, json);
        }
    }
}
