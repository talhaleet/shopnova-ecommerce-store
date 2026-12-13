using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using System.Text.Encodings.Web;
using Trendora.Hubs;
using Trendora.Models;
using Trendora.Models.Interfaces;
using Trendora.Services;

namespace Trendora.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly IProductRepository _productRepository;
        private readonly ICategoryRepository _categoryRepository;
        private readonly ICustomerRepository _customerRepository;
        private readonly IOrderRepository _orderRepository;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly ISiteSettingsService _siteSettingsService;
        private readonly IWebHostEnvironment _env;
        private readonly IEmailSender _emailSender;
        private readonly UserManager<Customer> _userManager;
        private readonly SignInManager<Customer> _signInManager;

        public AdminController(
            IProductRepository productRepository,
            ICategoryRepository categoryRepository,
            ICustomerRepository customerRepository,
            IOrderRepository orderRepository,
            IHubContext<NotificationHub> hubContext,
            ISiteSettingsService siteSettingsService,
            IWebHostEnvironment env,
            IEmailSender emailSender,
            UserManager<Customer> userManager,
            SignInManager<Customer> signInManager)
        {
            _productRepository = productRepository;
            _categoryRepository = categoryRepository;
            _customerRepository = customerRepository;
            _orderRepository = orderRepository;
            _hubContext = hubContext;
            _siteSettingsService = siteSettingsService;
            _env = env;
            _emailSender = emailSender;
            _userManager = userManager;
            _signInManager = signInManager;
        }

        public IActionResult Index()
        {
            try
            {
                var products = _productRepository.GetAllProducts().ToList();
                var categories = _categoryRepository.GetAllCategories().ToList();
                var customers = _customerRepository.GetAllCustomers().ToList();
                var orders = _orderRepository.GetAllOrders().ToList();

                var adminUsers = _userManager.GetUsersInRoleAsync("Admin").GetAwaiter().GetResult();
                var adminIds = adminUsers.Select(a => a.Id).ToHashSet();
                var currentAdmin = _userManager.GetUserAsync(User).GetAwaiter().GetResult();
                ViewBag.AdminEmail = currentAdmin?.Email ?? User.Identity?.Name ?? "admin@trendora.com";
                ViewBag.AdminIds = adminIds;

                var nonAdminCustomers = customers
                    .Where(c => !adminIds.Contains(c.Id))
                    .ToList();

                var validOrders = orders
                    .Where(o => !string.Equals(o.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var now = DateTime.Now;
                var currentMonthStart = new DateTime(now.Year, now.Month, 1);
                var prevMonthStart = currentMonthStart.AddMonths(-1);

                decimal productsThisMonth = products.Count(p => p.CreatedAt >= currentMonthStart);
                decimal productsPrevMonth = products.Count(p => p.CreatedAt >= prevMonthStart && p.CreatedAt < currentMonthStart);

                decimal ordersThisMonth = validOrders.Count(o => o.OrderDate >= currentMonthStart);
                decimal ordersPrevMonth = validOrders.Count(o => o.OrderDate >= prevMonthStart && o.OrderDate < currentMonthStart);

                decimal customersThisMonth = nonAdminCustomers.Count(c => c.CreatedAt >= currentMonthStart);
                decimal customersPrevMonth = nonAdminCustomers.Count(c => c.CreatedAt >= prevMonthStart && c.CreatedAt < currentMonthStart);

                decimal revenueThisMonth = validOrders.Where(o => o.OrderDate >= currentMonthStart).Sum(o => o.Total);
                decimal revenuePrevMonth = validOrders.Where(o => o.OrderDate >= prevMonthStart && o.OrderDate < currentMonthStart).Sum(o => o.Total);

                ViewBag.Categories = categories;
                ViewBag.Customers = customers;
                ViewBag.ProductsCount = products.Count;
                ViewBag.CategoriesCount = categories.Count;
                ViewBag.CustomersCount = nonAdminCustomers.Count;
                ViewBag.Orders = orders;
                ViewBag.TotalOrders = orders.Count;
                ViewBag.TotalRevenue = validOrders.Sum(o => o.Total);
                ViewBag.TotalCustomers = nonAdminCustomers.Count;
                ViewBag.SiteSettings = _siteSettingsService.GetSettings();

                ViewBag.ProductsGrowth = CalculateGrowthPercent(productsThisMonth, productsPrevMonth);
                ViewBag.OrdersGrowth = CalculateGrowthPercent(ordersThisMonth, ordersPrevMonth);
                ViewBag.CustomersGrowth = CalculateGrowthPercent(customersThisMonth, customersPrevMonth);
                ViewBag.RevenueGrowth = CalculateGrowthPercent(revenueThisMonth, revenuePrevMonth);

                ViewBag.SalesChartData = BuildSalesOverviewData(validOrders, "30d");
                ViewBag.CategoryChartData = BuildCategoryChartData(categories, products, validOrders);

                return View(products);
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/Index: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while loading dashboard.";
                return View(new List<Product>());
            }
        }

        #region Product Actions

        public IActionResult AddProduct()
        {

            return PartialView("_AddProduct");

        }


        [HttpGet]
        public IActionResult CreateProduct()
        {
            try
            {
                ViewBag.Categories = _categoryRepository.GetActiveCategories();
                return View(new Product());
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/CreateProduct GET: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while loading the form.";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateProduct(Product product, IFormFile? ImageFile)
        {
            var isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
            try
            {
                ModelState.Remove("ImageFile");
                if (ModelState.IsValid)
                {
                    if (ImageFile != null && ImageFile.Length > 0)
                    {
                        product.ImagePath = Helper.SaveImage(ImageFile, "Products");
                    }
                    else if (!string.IsNullOrWhiteSpace(product.ImagePath))
                    {
                        product.ImagePath = product.ImagePath.Trim();
                    }

                    _productRepository.AddProduct(product);
                    if (isAjax) return Json(new { success = true, message = "Product added successfully!" });
                    TempData["SuccessMessage"] = "Product added successfully!";
                    return RedirectToAction("Index");
                }

                var errors = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                if (isAjax) return BadRequest(new { success = false, message = string.IsNullOrWhiteSpace(errors) ? "Please check the form for errors." : errors });

                ViewBag.Categories = _categoryRepository.GetActiveCategories();
                return View(product);
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/CreateProduct POST: {ex.Message}");
                if (isAjax) return StatusCode(500, new { success = false, message = $"An error occurred: {ex.Message}" });
                ModelState.AddModelError("", $"An error occurred: {ex.Message}");
                ViewBag.Categories = _categoryRepository.GetActiveCategories();
                return View(product);
            }
        }

 

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateProduct(Product product, IFormFile? ImageFile)
        {
            var isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
            try
            {
                ModelState.Remove("ImageFile");

                if (!ModelState.IsValid)
                {
                    var errors = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                    if (isAjax) return BadRequest(new { success = false, message = string.IsNullOrWhiteSpace(errors) ? "Please check the form for errors." : errors });

                    TempData["ErrorMessage"] = string.IsNullOrWhiteSpace(errors) ? "Please check the form for errors." : errors;
                    return RedirectToAction("Index");
                }

                var existingProduct = _productRepository.GetProductById(product.ProductId);
                if (existingProduct == null)
                {
                    if (isAjax) return NotFound(new { success = false, message = "Product not found." });
                    TempData["ErrorMessage"] = "Product not found.";
                    return RedirectToAction("Index");
                }

                if (ImageFile != null && ImageFile.Length > 0)
                {
                    product.ImagePath = Helper.SaveImage(ImageFile, "Products");
                }
                else if (!string.IsNullOrWhiteSpace(product.ImagePath))
                {
                    product.ImagePath = product.ImagePath.Trim();
                }
                else
                {
                    product.ImagePath = existingProduct.ImagePath;
                }

                _productRepository.UpdateProduct(product);
                if (isAjax) return Json(new { success = true, message = "Product updated successfully!" });

                TempData["SuccessMessage"] = "Product updated successfully!";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/UpdateProduct: {ex.Message}");
                if (isAjax) return StatusCode(500, new { success = false, message = $"An error occurred: {ex.Message}" });
                TempData["ErrorMessage"] = $"An error occurred: {ex.Message}";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteProduct(int id)
        {
            try
            {
                var product = _productRepository.GetProductById(id);
                if (product == null)
                {
                    TempData["ErrorMessage"] = "Product not found.";
                    return RedirectToAction("Index");
                }

                _productRepository.DeleteProduct(id);
                TempData["SuccessMessage"] = "Product deleted successfully!";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/DeleteProduct: {ex.Message}");
                TempData["ErrorMessage"] = $"An error occurred: {ex.Message}";
                return RedirectToAction("Index");
            }
        }
        #endregion

        #region Category Actions
        [HttpGet]
        public IActionResult CreateCategory()
        {
            return View(new Category());
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CreateCategory(Category category, IFormFile? ImageFile)
        {
            var isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
            try
            {
                ModelState.Remove("ImageFile");
                if (ModelState.IsValid)
                {
                    if (ImageFile != null && ImageFile.Length > 0)
                    {
                        category.ImagePath = Helper.SaveImage(ImageFile, "Categories");
                    }
                    else if (!string.IsNullOrWhiteSpace(category.ImagePath))
                    {
                        category.ImagePath = category.ImagePath.Trim();
                    }

                    _categoryRepository.AddCategory(category);
                    if (isAjax) return Json(new { success = true, message = "Category added successfully!" });
                    TempData["SuccessMessage"] = "Category added successfully!";
                    return RedirectToAction("Index");
                }

                var errors = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                if (isAjax) return BadRequest(new { success = false, message = string.IsNullOrWhiteSpace(errors) ? "Please check the form for errors." : errors });
                return View(category);
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/CreateCategory: {ex.Message}");
                if (isAjax) return StatusCode(500, new { success = false, message = $"An error occurred: {ex.Message}" });
                ModelState.AddModelError("", $"An error occurred: {ex.Message}");
                return View(category);
            }
        }

        [HttpGet]
        public IActionResult EditCategory(int id)
        {
            try
            {
                var category = _categoryRepository.GetCategoryById(id);
                if (category == null)
                {
                    TempData["ErrorMessage"] = "Category not found.";
                    return RedirectToAction("Index");
                }
                return View(category);
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/EditCategory GET: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while loading the category.";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult UpdateCategory(Category category, IFormFile? ImageFile)
        {
            var isAjax = Request.Headers["X-Requested-With"] == "XMLHttpRequest";
            try
            {
                ModelState.Remove("ImageFile");
                if (ModelState.IsValid)
                {
                    var existingCategory = _categoryRepository.GetCategoryById(category.CategoryId);
                    if (existingCategory == null)
                    {
                        if (isAjax) return NotFound(new { success = false, message = "Category not found." });
                        TempData["ErrorMessage"] = "Category not found.";
                        return RedirectToAction("Index");
                    }

                    if (ImageFile != null && ImageFile.Length > 0)
                    {
                        category.ImagePath = Helper.SaveImage(ImageFile, "Categories");
                    }
                    else if (!string.IsNullOrWhiteSpace(category.ImagePath))
                    {
                        category.ImagePath = category.ImagePath.Trim();
                    }
                    else
                    {
                        category.ImagePath = existingCategory.ImagePath;
                    }

                    _categoryRepository.UpdateCategory(category);
                    if (isAjax) return Json(new { success = true, message = "Category updated successfully!" });
                    TempData["SuccessMessage"] = "Category updated successfully!";
                    return RedirectToAction("Index");
                }

                var errors = string.Join(" ", ModelState.Values.SelectMany(v => v.Errors).Select(e => e.ErrorMessage));
                if (isAjax) return BadRequest(new { success = false, message = string.IsNullOrWhiteSpace(errors) ? "Please check the form for errors." : errors });
                return View(category);
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/UpdateCategory: {ex.Message}");
                if (isAjax) return StatusCode(500, new { success = false, message = $"An error occurred: {ex.Message}" });
                ModelState.AddModelError("", $"An error occurred: {ex.Message}");
                return View(category);
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteCategory(int id, bool deleteProducts = false)
        {
            try
            {
                var category = _categoryRepository.GetCategoryById(id);
                if (category == null)
                {
                    TempData["ErrorMessage"] = "Category not found.";
                    return RedirectToAction("Index");
                }

                if (deleteProducts)
                {
                    // Delete all products in this category first
                    var products = _productRepository.GetProductsByCategory(id);
                    foreach (var product in products)
                    {
                        _productRepository.DeleteProduct(product.ProductId);
                    }

                    // Then delete the category
                    _categoryRepository.DeleteCategory(id);
                    TempData["SuccessMessage"] = $"Category and {products.Count()} products deleted successfully!";
                }
                else
                {
                    // Only delete category (products will have CategoryId set to null)
                    _categoryRepository.DeleteCategory(id);
                    TempData["SuccessMessage"] = "Category deleted successfully! Products in this category now have no category.";
                }

                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/DeleteCategory: {ex.Message}");
                TempData["ErrorMessage"] = $"An error occurred: {ex.Message}";
                return RedirectToAction("Index");
            }
        }
        #endregion

        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult DeleteCustomer(string id)
        {
            try
            {
                _customerRepository.DeleteCustomer(id);
                TempData["SuccessMessage"] = "Customer deleted successfully!";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in Admin/DeleteCustomer: {ex.Message}");
                TempData["ErrorMessage"] = $"An error occurred: {ex.Message}";
                return RedirectToAction("Index");
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateOrderStatus(int orderId, string newStatus)
        {
            try
            {
                Console.WriteLine($"=== UpdateOrderStatus Called ===");
                Console.WriteLine($"OrderId: {orderId}, NewStatus: {newStatus}");

                if (orderId <= 0)
                {
                    return Json(new { success = false, message = "Invalid order ID." });
                }

               
                var validStatuses = new[] { "Pending", "Processing", "Shipped", "Delivered", "Cancelled" };
                if (!validStatuses.Contains(newStatus))
                {
                    return Json(new { success = false, message = "Invalid status value." });
                }

                // Get the order
                var order = _orderRepository.GetOrderById(orderId);
                if (order == null)
                {
                    return Json(new { success = false, message = "Order not found." });
                }

                // Update the status and timestamps
                order.Status = newStatus;
                order.UpdatedAt = DateTime.Now;

                // Update payment status based on order status
                if (newStatus == "Delivered")
                {
                    order.PaymentStatus = "Paid";
                }
                else if (newStatus == "Cancelled")
                {
                    order.PaymentStatus = "Cancelled";
                }

                // Save changes using UpdateOrder method
                _orderRepository.UpdateOrder(order);

                // If order was marked Delivered, send instant delivery confirmation email to customer
                if (newStatus == "Delivered")
                {
                    try
                    {
                        var customer = _customerRepository.GetCustomerById(order.CustomerId);
                        var customerEmail = customer?.Email ?? order.Customer?.Email;
                        if (!string.IsNullOrWhiteSpace(customerEmail))
                        {
                            var settings = _siteSettingsService.GetSettings();
                            var brandName = HtmlEncoder.Default.Encode(settings.BrandName);
                            var customerName = HtmlEncoder.Default.Encode(!string.IsNullOrWhiteSpace(customer?.FullName) ? customer.FullName : "Valued Customer");
                            var html = $@"
                            <div style='font-family: Arial, Helvetica, sans-serif; max-width: 560px; margin: 0 auto; border: 1px solid #e5e7eb; border-radius: 10px; overflow: hidden;'>
                                <div style='background: #111827; color: #ffffff; padding: 20px 24px; text-align: center;'>
                                    <h2 style='margin: 0; letter-spacing: 3px;'>{brandName.ToUpperInvariant()}</h2>
                                </div>
                                <div style='padding: 24px; color: #1f2937;'>
                                    <h3 style='margin: 0 0 10px; color: #16a34a;'>Your Order Has Been Delivered!</h3>
                                    <p style='margin: 0 0 14px; line-height: 1.6; color: #4b5563;'>
                                        Hi <strong>{customerName}</strong>,<br />
                                        Great news! Your order <strong>#{order.OrderNumber}</strong> (Total: <strong>Rs {order.Total:N0}</strong>) has been delivered. We hope you love your purchase!
                                    </p>
                                    <p style='margin: 0; font-size: 13px; color: #6b7280;'>Thank you for shopping with {brandName}.</p>
                                </div>
                            </div>";

                            await _emailSender.SendEmailAsync(customerEmail, $"Order Delivered #{order.OrderNumber} — {settings.BrandName}", html);
                        }
                    }
                    catch (Exception mailEx)
                    {
                        Logger.LogMessage($"Order #{orderId} delivered, but delivery email failed: {mailEx.Message}");
                    }
                }

                Console.WriteLine($"Order #{orderId} status updated to {newStatus}");
                return Json(new
                {
                    success = true,
                    message = "Status updated successfully.",
                    status = newStatus,
                    paymentStatus = order.PaymentStatus
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in UpdateOrderStatus: {ex.Message}");
                Logger.LogMessage($"Error in Admin/UpdateOrderStatus: {ex.Message}");
                return Json(new { success = false, message = $"An error occurred: {ex.Message}" });
            }
        }


        // Add these methods to your existing AdminController class

        [HttpGet]
        public IActionResult GetMonthlySalesData()
        {
            try
            {
                // Sample data - replace with your actual data
                var monthlyData = new[]
                {
            new { Month = "Jan", Sales = 45000, Orders = 45 },
            new { Month = "Feb", Sales = 52000, Orders = 52 },
            new { Month = "Mar", Sales = 48000, Orders = 48 },
            new { Month = "Apr", Sales = 61000, Orders = 61 },
            new { Month = "May", Sales = 55000, Orders = 55 },
            new { Month = "Jun", Sales = 72000, Orders = 72 }
        };

                return Json(monthlyData);
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in GetMonthlySalesData: {ex.Message}");
                return Json(new { error = "Failed to load sales data" });
            }
        }

        public async Task<IActionResult> GetProductDetailsAjax(int id)
        {
            var product = _productRepository.GetProductById(id);

            if (product == null)
            {
                return Json(new { success = false, message = "Product not found" });
            }

            return Json(new
            {
                success = true,
                product = new
                {
                    productId = product.ProductId,
                    name = product.Name,
                    description = product.Description,
                    price = product.Price,
                    originalPrice = product.OriginalPrice,
                    brand = product.Brand,
                    size = product.Size,
                    color = product.Color,
                    rating = product.Rating,
                    quantity = product.Quantity,
                    imagePath = product.ImagePath,
                    isNew = product.IsNew,
                    isSale = product.IsSale,
                    categoryName = product.Category?.Name
                }
            });
        }

        [HttpGet]
        public IActionResult GetSalesOverview(string period = "30d")
        {
            try
            {
                var orders = _orderRepository.GetAllOrders()
                    .Where(o => !string.Equals(o.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                var data = BuildSalesOverviewData(orders, period);
                return Json(data);
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in GetSalesOverview: {ex.Message}");
                return Json(new List<object>());
            }
        }

        [HttpGet]
        public IActionResult GetCategoryWiseSales()
        {
            try
            {
                var categories = _categoryRepository.GetAllCategories().ToList();
                var products = _productRepository.GetAllProducts().ToList();
                var orders = _orderRepository.GetAllOrders()
                    .Where(o => !string.Equals(o.Status, "Cancelled", StringComparison.OrdinalIgnoreCase))
                    .ToList();

                return Json(BuildCategoryChartData(categories, products, orders));
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in GetCategoryWiseSales: {ex.Message}");
                return Json(new { error = "Failed to load category data" });
            }
        }

        private static double CalculateGrowthPercent(decimal currentMonth, decimal previousMonth)
        {
            if (previousMonth == 0)
            {
                return currentMonth > 0 ? 100.0 : 0.0;
            }
            return Math.Round((double)((currentMonth - previousMonth) / previousMonth * 100m), 1);
        }

        private static List<object> BuildSalesOverviewData(List<Order> validOrders, string period)
        {
            var result = new List<object>();
            var today = DateTime.Today;

            if (period == "7d")
            {
                for (int i = 6; i >= 0; i--)
                {
                    var day = today.AddDays(-i);
                    var total = validOrders
                        .Where(o => o.OrderDate.Date == day)
                        .Sum(o => o.Total);
                    result.Add(new { Label = day.ToString("MMM dd"), Sales = total });
                }
            }
            else if (period == "90d")
            {
                for (int i = 2; i >= 0; i--)
                {
                    var monthStart = new DateTime(today.Year, today.Month, 1).AddMonths(-i);
                    var monthEnd = monthStart.AddMonths(1);
                    var total = validOrders
                        .Where(o => o.OrderDate >= monthStart && o.OrderDate < monthEnd)
                        .Sum(o => o.Total);
                    result.Add(new { Label = monthStart.ToString("MMM yyyy"), Sales = total });
                }
            }
            else
            {
                // Default: Last 30 days in 6 clean 5-day intervals
                for (int i = 5; i >= 0; i--)
                {
                    var endDay = today.AddDays(-i * 5);
                    var startDay = endDay.AddDays(-4);
                    var total = validOrders
                        .Where(o => o.OrderDate.Date >= startDay && o.OrderDate.Date <= endDay)
                        .Sum(o => o.Total);
                    result.Add(new { Label = $"{startDay:MMM dd}-{endDay:dd}", Sales = total });
                }
            }

            return result;
        }

        private static object BuildCategoryChartData(List<Category> categories, List<Product> products, List<Order> validOrders)
        {
            var productCategoryMap = products
                .Where(p => p.CategoryId.HasValue)
                .ToDictionary(p => p.ProductId, p => p.CategoryId!.Value);

            var orderItems = validOrders
                .Where(o => o.OrderItems != null)
                .SelectMany(o => o.OrderItems)
                .ToList();

            var revenueByCategory = new Dictionary<int, decimal>();
            foreach (var item in orderItems)
            {
                if (productCategoryMap.TryGetValue(item.ProductId, out var catId))
                {
                    revenueByCategory[catId] = revenueByCategory.GetValueOrDefault(catId) + item.TotalPrice;
                }
            }

            bool hasRevenue = revenueByCategory.Values.Any(v => v > 0);

            var items = categories.Select(c =>
            {
                var productCount = products.Count(p => p.CategoryId == c.CategoryId);
                var revenue = revenueByCategory.GetValueOrDefault(c.CategoryId, 0m);
                return new
                {
                    Category = c.Name,
                    Value = hasRevenue ? (double)revenue : (double)productCount,
                    Products = productCount,
                    Revenue = revenue
                };
            }).Where(x => x.Products > 0 || x.Revenue > 0).ToList();

            return new
            {
                mode = hasRevenue ? "revenue" : "products",
                items
            };
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateSiteSettings(SiteSettings model, IFormFile? saleVideoFile)
        {
            try
            {
                var current = _siteSettingsService.GetSettings();

                if (saleVideoFile != null && saleVideoFile.Length > 0)
                {
                    var ext = Path.GetExtension(saleVideoFile.FileName).ToLowerInvariant();
                    var allowedExts = new[] { ".mp4", ".webm", ".ogg", ".mov" };
                    if (!allowedExts.Contains(ext))
                    {
                        return Json(new { success = false, message = "Only video files (.mp4, .webm, .ogg, .mov) are allowed." });
                    }

                    var assetsDir = Path.Combine(_env.WebRootPath, "LocalAssets");
                    Directory.CreateDirectory(assetsDir);
                    var fileName = $"sale_{DateTime.UtcNow:yyyyMMddHHmmss}{ext}";
                    var fullPath = Path.Combine(assetsDir, fileName);

                    await using var stream = new FileStream(fullPath, FileMode.Create);
                    await saleVideoFile.CopyToAsync(stream);

                    model.SaleVideoUrl = $"/LocalAssets/{fileName}";
                }
                else if (string.IsNullOrWhiteSpace(model.SaleVideoUrl))
                {
                    model.SaleVideoUrl = current.SaleVideoUrl;
                }

                if (string.IsNullOrWhiteSpace(model.SmtpPassword))
                {
                    model.SmtpPassword = current.SmtpPassword;
                }

                if (string.IsNullOrWhiteSpace(model.SmtpHost))
                {
                    model.SmtpHost = current.SmtpHost;
                }

                if (model.SmtpPort <= 0)
                {
                    model.SmtpPort = current.SmtpPort;
                }

                // Preserve Admin-selected featured & trending product IDs
                model.FeaturedProductIds = current.FeaturedProductIds ?? new List<int>();
                model.TrendingProductIds = current.TrendingProductIds ?? new List<int>();

                await _siteSettingsService.SaveSettingsAsync(model);

                return Json(new
                {
                    success = true,
                    message = "Site customization saved successfully!",
                    brandName = model.BrandName,
                    saleVideoUrl = model.SaleVideoUrl
                });
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in UpdateSiteSettings: {ex.Message}");
                return Json(new { success = false, message = $"Failed to save settings: {ex.Message}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleFeaturedProduct(int id)
        {
            try
            {
                var product = _productRepository.GetProductById(id);
                if (product == null)
                {
                    return Json(new { success = false, message = "Product not found." });
                }

                var settings = _siteSettingsService.GetSettings();
                settings.FeaturedProductIds ??= new List<int>();

                // Clean out IDs for products that no longer exist
                var allProductIds = _productRepository.GetAllProducts().Select(p => p.ProductId).ToHashSet();
                settings.FeaturedProductIds = settings.FeaturedProductIds.Where(pid => allProductIds.Contains(pid)).Distinct().ToList();

                bool isFeatured;
                if (settings.FeaturedProductIds.Contains(id))
                {
                    settings.FeaturedProductIds.Remove(id);
                    isFeatured = false;
                }
                else
                {
                    if (settings.FeaturedProductIds.Count >= 4)
                    {
                        return Json(new { success = false, message = "Maximum 4 Featured products allowed. Please unfeature one first." });
                    }
                    settings.FeaturedProductIds.Add(id);
                    isFeatured = true;
                }

                await _siteSettingsService.SaveSettingsAsync(settings);

                return Json(new
                {
                    success = true,
                    isFeatured,
                    count = settings.FeaturedProductIds.Count,
                    message = isFeatured
                        ? $"'{product.Name}' added to Featured Products ({settings.FeaturedProductIds.Count}/4)."
                        : $"'{product.Name}' removed from Featured Products ({settings.FeaturedProductIds.Count}/4)."
                });
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in ToggleFeaturedProduct: {ex.Message}");
                return Json(new { success = false, message = "Failed to update featured status." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleTrendingProduct(int id)
        {
            try
            {
                var product = _productRepository.GetProductById(id);
                if (product == null)
                {
                    return Json(new { success = false, message = "Product not found." });
                }

                var settings = _siteSettingsService.GetSettings();
                settings.TrendingProductIds ??= new List<int>();

                // Clean out IDs for products that no longer exist
                var allProductIds = _productRepository.GetAllProducts().Select(p => p.ProductId).ToHashSet();
                settings.TrendingProductIds = settings.TrendingProductIds.Where(pid => allProductIds.Contains(pid)).Distinct().ToList();

                bool isTrending;
                if (settings.TrendingProductIds.Contains(id))
                {
                    settings.TrendingProductIds.Remove(id);
                    isTrending = false;
                }
                else
                {
                    if (settings.TrendingProductIds.Count >= 4)
                    {
                        return Json(new { success = false, message = "Maximum 4 Trending products allowed. Please remove one first." });
                    }
                    settings.TrendingProductIds.Add(id);
                    isTrending = true;
                }

                await _siteSettingsService.SaveSettingsAsync(settings);

                return Json(new
                {
                    success = true,
                    isTrending,
                    count = settings.TrendingProductIds.Count,
                    message = isTrending
                        ? $"'{product.Name}' added to Trending Products ({settings.TrendingProductIds.Count}/4)."
                        : $"'{product.Name}' removed from Trending Products ({settings.TrendingProductIds.Count}/4)."
                });
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in ToggleTrendingProduct: {ex.Message}");
                return Json(new { success = false, message = "Failed to update trending status." });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendCustomerEmail(string toEmail, string subject, string message)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(toEmail) || string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(message))
                {
                    return BadRequest(new { success = false, message = "Email, subject, and message are all required." });
                }

                var settings = _siteSettingsService.GetSettings();
                var brandName = HtmlEncoder.Default.Encode(settings.BrandName);
                var safeSubject = subject.Trim();
                var safeBody = HtmlEncoder.Default.Encode(message.Trim()).Replace("\r\n", "<br>").Replace("\n", "<br>");

                var html = $@"
                <div style='font-family: Arial, Helvetica, sans-serif; max-width: 580px; margin: 0 auto; border: 1px solid #e5e7eb; border-radius: 10px; overflow: hidden;'>
                    <div style='background: #111827; color: #ffffff; padding: 20px 24px;'>
                        <h2 style='margin: 0; letter-spacing: 2px;'>{brandName.ToUpperInvariant()}</h2>
                    </div>
                    <div style='padding: 24px; color: #1f2937; font-size: 15px; line-height: 1.6;'>
                        {safeBody}
                    </div>
                    <div style='background: #f9fafb; border-top: 1px solid #e5e7eb; padding: 14px 24px; font-size: 12px; color: #6b7280;'>
                        Sent by {brandName} Support Team
                    </div>
                </div>";

                await _emailSender.SendEmailAsync(toEmail.Trim(), safeSubject, html);

                return Json(new { success = true, message = $"Email sent successfully to {toEmail.Trim()}!" });
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in SendCustomerEmail: {ex.Message}");
                return StatusCode(500, new { success = false, message = $"Failed to send email: {ex.Message}" });
            }
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateAdminCredentials(
            string newEmail,
            string currentPassword,
            string? newPassword,
            string? confirmPassword)
        {
            try
            {
                var adminUser = await _userManager.GetUserAsync(User);
                if (adminUser == null)
                {
                    return Unauthorized(new { success = false, message = "Admin session not found. Please sign in again." });
                }

                if (string.IsNullOrWhiteSpace(currentPassword))
                {
                    return BadRequest(new { success = false, message = "Current password is required to update credentials." });
                }

                var isCurrentValid = await _userManager.CheckPasswordAsync(adminUser, currentPassword);
                if (!isCurrentValid)
                {
                    return BadRequest(new { success = false, message = "Current password is incorrect." });
                }

                var trimmedEmail = (newEmail ?? string.Empty).Trim();
                if (string.IsNullOrWhiteSpace(trimmedEmail) || !new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(trimmedEmail))
                {
                    return BadRequest(new { success = false, message = "Please enter a valid email address." });
                }

                bool emailChanged = !string.Equals(adminUser.Email, trimmedEmail, StringComparison.OrdinalIgnoreCase);
                bool passwordChanged = !string.IsNullOrWhiteSpace(newPassword);

                if (!emailChanged && !passwordChanged)
                {
                    return BadRequest(new { success = false, message = "No changes detected. Enter a new email or new password." });
                }

                if (passwordChanged && newPassword != confirmPassword)
                {
                    return BadRequest(new { success = false, message = "New password and confirmation password do not match." });
                }

                if (emailChanged)
                {
                    var existingWithEmail = await _userManager.FindByEmailAsync(trimmedEmail);
                    if (existingWithEmail != null && existingWithEmail.Id != adminUser.Id)
                    {
                        return BadRequest(new { success = false, message = "This email address is already in use by another account." });
                    }

                    var emailRes = await _userManager.SetEmailAsync(adminUser, trimmedEmail);
                    if (!emailRes.Succeeded)
                    {
                        return BadRequest(new { success = false, message = string.Join(" ", emailRes.Errors.Select(e => e.Description)) });
                    }

                    var userNameRes = await _userManager.SetUserNameAsync(adminUser, trimmedEmail);
                    if (!userNameRes.Succeeded)
                    {
                        return BadRequest(new { success = false, message = string.Join(" ", userNameRes.Errors.Select(e => e.Description)) });
                    }

                    adminUser.EmailConfirmed = true;
                    await _userManager.UpdateAsync(adminUser);
                }

                if (passwordChanged)
                {
                    var pwdRes = await _userManager.ChangePasswordAsync(adminUser, currentPassword, newPassword!);
                    if (!pwdRes.Succeeded)
                    {
                        return BadRequest(new { success = false, message = string.Join(" ", pwdRes.Errors.Select(e => e.Description)) });
                    }
                }

                await _signInManager.RefreshSignInAsync(adminUser);

                return Json(new
                {
                    success = true,
                    email = adminUser.Email,
                    message = "Admin credentials updated successfully!"
                });
            }
            catch (Exception ex)
            {
                Logger.LogMessage($"Error in UpdateAdminCredentials: {ex.Message}");
                return StatusCode(500, new { success = false, message = $"An error occurred: {ex.Message}" });
            }
        }
    }
}