namespace Trendora.Models
{
    public class SiteSettings
    {
        // Brand
        public string BrandName { get; set; } = "ShopNova";
        public string BrandTagline { get; set; } = "Discover Quality Products at Everyday Prices";
        public string HeroTitle { get; set; } = "Welcome to Our Store";
        public string HeroButtonText { get; set; } = "Shop Now";
        public string CurrencySymbol { get; set; } = "Rs";
        public string DeliveryDaysText { get; set; } = "3–5 business days";

        // Email / SMTP
        public string SmtpHost { get; set; } = "smtp.gmail.com";
        public int SmtpPort { get; set; } = 587;
        public string SmtpEmail { get; set; } = string.Empty;
        public string SmtpPassword { get; set; } = string.Empty;
        public bool SmtpEnableSsl { get; set; } = true;

        // Shared Background (Auth pages + Home Hero)
        public string BackgroundImageUrl { get; set; } =
            "https://images.unsplash.com/photo-1441986300917-64674bd600d8?ixlib=rb-4.0.3&auto=format&fit=crop&w=1950&q=80";

        // Black Announcement Banner
        public string AnnouncementText { get; set; } =
            "🔥 BIG SALE LIVE NOW! Special Discounts Across All Collections • Limited Time Offer!";

        // Contact & Social Links
        public string WhatsAppNumber { get; set; } = "923001234567";
        public string StoreAddress { get; set; } = "Main Boulevard, Commercial Area\nLahore, Pakistan";
        public string ContactPhone { get; set; } = "+92 300 1234567";
        public string ContactPhoneHours { get; set; } = "Mon–Sat: 9:00 AM – 8:00 PM";
        public string SupportEmail { get; set; } = string.Empty;
        public string InfoEmail { get; set; } = string.Empty;
        public string BusinessHours { get; set; } = "Monday - Friday: 9:00 AM - 8:00 PM\nSaturday: 10:00 AM - 6:00 PM\nSunday: Closed";
        public string FacebookUrl { get; set; } = "#";
        public string InstagramUrl { get; set; } = "#";
        public string TwitterUrl { get; set; } = "#";

        // Editable Footer Static Pages
        public string FaqContent { get; set; } =
            "Q: How long does delivery take?\nA: Orders are processed promptly and typically delivered within 3–5 business days.\n\nQ: What payment methods do you accept?\nA: We currently accept Cash on Delivery (COD) for a simple, worry-free shopping experience.\n\nQ: How can I track or check my order?\nA: Sign in to your account and visit the My Account page to view all your orders and their current status.\n\nQ: How can I contact customer support?\nA: You can reach us anytime through our Contact Us page, email, or WhatsApp chat.";

        public string ShippingReturnsContent { get; set; } =
            "Shipping Policy\nWe deliver nationwide with reliable courier partners. Shipping charges (if any) are clearly displayed at checkout before you place your order. Standard delivery takes 3–5 business days.\n\nReturns & Exchanges\nIf you receive a damaged, defective, or incorrect item, please contact our support team within 7 days of delivery with your order number. Items must be unused and in their original packaging to qualify for a return or exchange.";

        public string StoreGuideContent { get; set; } =
            "How to Shop With Us\n1. Browse our collections in Explore, New Arrivals, or Sale.\n2. Use filters by category, price range, size, brand, color, and rating to find exactly what you need.\n3. Click View Details to inspect product information and add items to your cart.\n4. Proceed to Checkout, enter your shipping details, choose your payment method, and confirm your order.\n5. Receive instant email confirmation and track your order from your Account page.";

        public string PrivacyPolicyContent { get; set; } =
            "Your Privacy Matters\nWe collect only the information needed to process your orders, deliver your products, and support your account (such as your name, email address, phone number, and shipping address).\n\nHow We Use Your Data\nYour information is used solely for order fulfillment, customer support, and essential account notifications. We never sell or share your personal details with third parties for marketing purposes.\n\nSecurity\nWe take reasonable technical measures to protect your account and personal information. If you have any privacy questions, please contact our support team.";

        public string TermsOfServiceContent { get; set; } =
            "General Terms\nBy using our store and placing an order, you agree to provide accurate contact and shipping information.\n\nPricing & Availability\nAll prices and product availability are subject to change without prior notice. If an ordered item becomes unavailable, our support team will contact you promptly.\n\nOrders & Cancellations\nPending orders may be cancelled before dispatch. Once an order is shipped, standard return and exchange guidelines apply.";

        // Checkout Pricing (Shipping & Tax)
        public decimal ShippingCost { get; set; } = 0.00m;
        public decimal TaxPercentage { get; set; } = 0.0m;

        // Sale / Advertisement Section
        public string SaleVideoUrl { get; set; } = "/LocalAssets/vid.mp4";
        public string SaleBadgeText { get; set; } = "LIMITED TIME OFFER";
        public string SaleTitleHighlight { get; set; } = "Season's";
        public string SaleTitleMain { get; set; } = "Biggest Sale";
        public string SaleDiscountText { get; set; } = "40%";
        public string SaleDiscountSuffix { get; set; } = "OFF";
        public string SaleDescription { get; set; } =
            "Upgrade your collection with top-quality products at unbeatable prices. Our biggest sale of the season is here!";
        public string SaleFeature1 { get; set; } = "Premium Quality: Carefully curated products for you";
        public string SaleFeature2 { get; set; } = "Fast Delivery: Reliable nationwide shipping";
        public string SaleFeature3 { get; set; } = "Easy Returns: Hassle-free return policy";
        public string SaleFeature4 { get; set; } = "New Arrivals Included: Latest items also on sale";
        public DateTime SaleEndDate { get; set; } = DateTime.Now.AddDays(7);

        // Admin-selected Featured & Trending Products shown on Home page (max 4 each)
        public List<int> FeaturedProductIds { get; set; } = new();
        public List<int> TrendingProductIds { get; set; } = new();
    }
}
