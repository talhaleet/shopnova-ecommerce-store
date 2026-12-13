using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Trendora.Hubs;
using Trendora.Models;
using Trendora.Models.Interfaces;
using Trendora.Models.ViewModels;
using Trendora.Services;

namespace Trendora.Controllers
{
    [Authorize]
    public class CheckoutController : Controller
    {
        private readonly ICartRepository _cartRepository;
        private readonly IOrderRepository _orderRepository;
        private readonly IProductRepository _productRepository;
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly IHubContext<NotificationHub> _hubContext;
        private readonly IRichEmailSender _emailSender;
        private readonly ISiteSettingsService _siteSettingsService;
        private readonly IWebHostEnvironment _env;

        public CheckoutController(
            ICartRepository cartRepository,
            IOrderRepository orderRepository,
            IProductRepository productRepository,
            IHttpContextAccessor httpContextAccessor,
            IHubContext<NotificationHub> hubContext,
            IRichEmailSender emailSender,
            ISiteSettingsService siteSettingsService,
            IWebHostEnvironment env)
        {
            _cartRepository = cartRepository;
            _orderRepository = orderRepository;
            _productRepository = productRepository;
            _httpContextAccessor = httpContextAccessor;
            _hubContext = hubContext;
            _emailSender = emailSender;
            _siteSettingsService = siteSettingsService;
            _env = env;
        }

        private string GetCartId()
        {
            var cartRepo = _cartRepository as Trendora.Models.Repositories.CartRepository;
            return cartRepo?.GetOrCreateCartId() ?? Guid.NewGuid().ToString();
        }

        // GET: /Checkout
        [HttpGet]
        public IActionResult Index()
        {
            try
            {
                var cartId = GetCartId();
                var cart = _cartRepository.GetCart(cartId);

                if (!cart.Items.Any())
                {
                    TempData["ErrorMessage"] = "Your cart is empty. Please add items before checkout.";
                    return RedirectToAction("Index", "Cart");
                }

                // Check stock availability
                var outOfStockItems = new List<string>();
                foreach (var item in cart.Items)
                {
                    var product = _productRepository.GetProductById(item.ProductId);
                    if (product == null || product.Quantity < item.Quantity)
                    {
                        outOfStockItems.Add(item.ProductName);
                    }
                }

                if (outOfStockItems.Any())
                {
                    TempData["ErrorMessage"] = $"The following items are out of stock: {string.Join(", ", outOfStockItems)}";
                    return RedirectToAction("Index", "Cart");
                }

                // Get current user info if available
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                var userEmail = User.FindFirstValue(ClaimTypes.Email);
                var userName = User.FindFirstValue(ClaimTypes.Name);

                ViewBag.Cart = cart;
                ViewBag.UserEmail = userEmail;
                ViewBag.UserName = userName;

                return View();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in Checkout/Index: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while loading checkout page.";
                return RedirectToAction("Index", "Cart");
            }
        }

        // POST: /Checkout/PlaceOrder
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> PlaceOrder([FromForm] CheckoutViewModel model)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    TempData["ErrorMessage"] = "Please fill in all required fields correctly.";
                    return RedirectToAction("Index");
                }

                var cartId = GetCartId();
                var cart = _cartRepository.GetCart(cartId);

                if (!cart.Items.Any())
                {
                    TempData["ErrorMessage"] = "Your cart is empty.";
                    return RedirectToAction("Index", "Cart");
                }

                // Final stock validation
                var insufficientStockItems = new List<string>();
                foreach (var item in cart.Items)
                {
                    var product = _productRepository.GetProductById(item.ProductId);
                    if (product == null || product.Quantity < item.Quantity)
                    {
                        insufficientStockItems.Add(item.ProductName);
                    }
                }

                if (insufficientStockItems.Any())
                {
                    TempData["ErrorMessage"] = $"The following items are no longer available in requested quantity: {string.Join(", ", insufficientStockItems)}";
                    return RedirectToAction("Index", "Cart");
                }

                // Get current user
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                var userEmail = User.FindFirstValue(ClaimTypes.Email);
                var userName = User.FindFirstValue(ClaimTypes.Name) ?? "Customer";

                // Generate order number
                var orderNumber = GenerateOrderNumber();

                var siteSettings = _siteSettingsService.GetSettings();
                var subtotal = cart.TotalPrice;
                var shippingCost = siteSettings.ShippingCost;
                var taxAmount = Math.Round(subtotal * (siteSettings.TaxPercentage / 100m), 2);

                // Create order
                var order = new Order
                {
                    CustomerId = userId ?? "guest",
                    OrderNumber = orderNumber,
                    OrderDate = DateTime.Now,
                    Status = "Pending",
                    ShippingAddress = model.ShippingAddress,
                    PaymentMethod = model.PaymentMethod,
                    PaymentStatus = "Pending",
                    Shipping = shippingCost,
                    Tax = taxAmount,
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now
                };

                // Create and save order using synchronous method
                var createdOrder = _orderRepository.CreateOrder(order, cart.Items.ToList());

                if (createdOrder == null)
                {
                    TempData["ErrorMessage"] = "Failed to create order. Please try again.";
                    return RedirectToAction("Index");
                }

                // Update order with items and calculate total
                createdOrder = _orderRepository.GetOrderById(createdOrder.OrderId);

                // Send real-time notification to admin
                var customerFullName = !string.IsNullOrWhiteSpace(model.FirstName) || !string.IsNullOrWhiteSpace(model.LastName)
                    ? $"{model.FirstName} {model.LastName}".Trim()
                    : userName;
                var recipientEmail = !string.IsNullOrWhiteSpace(model.Email)
                    ? model.Email.Trim()
                    : (!string.IsNullOrWhiteSpace(userEmail) ? userEmail : createdOrder.Customer?.Email);

                await SendOrderNotification(createdOrder, customerFullName);

                // Send instant order confirmation email to customer
                if (!string.IsNullOrWhiteSpace(recipientEmail))
                {
                    await SendOrderConfirmationEmail(createdOrder, recipientEmail, customerFullName);
                }

                // Send instant new-order notification email to Admin with customer details & product table
                await SendAdminNewOrderEmail(createdOrder, customerFullName, recipientEmail ?? "", model.PhoneNumber ?? "");

                // Clear cart after successful order
                _cartRepository.ClearCart(cartId);

                TempData["SuccessMessage"] = $"Order #{createdOrder.OrderNumber} placed successfully!";

                // Redirect to confirmation page
                return RedirectToAction("ConfirmOrder", new { orderId = createdOrder.OrderId });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error placing order: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while placing your order. Please try again.";
                return RedirectToAction("Index");
            }
        }

        // GET: /Checkout/ConfirmOrder/{orderId}
        [HttpGet]
        public IActionResult ConfirmOrder(int orderId)
        {
            try
            {
                var order = _orderRepository.GetOrderById(orderId);

                if (order == null)
                {
                    TempData["ErrorMessage"] = "Order not found.";
                    return RedirectToAction("Index", "Home");
                }

                // Verify current user owns this order
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (order.CustomerId != userId && order.CustomerId != "guest")
                {
                    TempData["ErrorMessage"] = "You don't have permission to view this order.";
                    return RedirectToAction("Index", "Home");
                }

                return View(order);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ConfirmOrder: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while loading order confirmation.";
                return RedirectToAction("Index", "Home");
            }
        }

        // GET: /Checkout/MyOrders
        [HttpGet]
        public IActionResult MyOrders()
        {
            try
            {
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (string.IsNullOrEmpty(userId))
                {
                    TempData["ErrorMessage"] = "Please login to view your orders.";
                    return RedirectToAction("Login", "Account", new { returnUrl = "/Checkout/MyOrders" });
                }

                var orders = _orderRepository.GetCustomerOrders(userId);

                return View(orders);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in MyOrders: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while loading your orders.";
                return RedirectToAction("Index", "Home");
            }
        }

        // GET: /Checkout/OrderDetails/{orderId}
        [HttpGet]
        public IActionResult OrderDetails(int orderId)
        {
            try
            {
                var order = _orderRepository.GetOrderById(orderId);

                if (order == null)
                {
                    TempData["ErrorMessage"] = "Order not found.";
                    return RedirectToAction("MyOrders");
                }

                // Verify current user owns this order
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (order.CustomerId != userId)
                {
                    TempData["ErrorMessage"] = "You don't have permission to view this order.";
                    return RedirectToAction("MyOrders");
                }

                return View(order);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in OrderDetails: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while loading order details.";
                return RedirectToAction("MyOrders");
            }
        }

        // POST: /Checkout/CancelOrder/{orderId}
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult CancelOrder(int orderId)
        {
            try
            {
                var order = _orderRepository.GetOrderById(orderId);

                if (order == null)
                {
                    TempData["ErrorMessage"] = "Order not found.";
                    return RedirectToAction("MyOrders");
                }

                // Verify current user owns this order
                var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
                if (order.CustomerId != userId)
                {
                    TempData["ErrorMessage"] = "You don't have permission to cancel this order.";
                    return RedirectToAction("MyOrders");
                }

                // Check if order can be cancelled (only pending orders)
                if (order.Status != "Pending")
                {
                    TempData["ErrorMessage"] = $"Order cannot be cancelled. Current status: {order.Status}";
                    return RedirectToAction("OrderDetails", new { orderId });
                }

                // Update order status to cancelled
                var success = _orderRepository.UpdateOrderStatus(orderId, "Cancelled");

                if (success)
                {
                    TempData["SuccessMessage"] = "Order has been cancelled successfully.";
                }
                else
                {
                    TempData["ErrorMessage"] = "Failed to cancel order. Please try again.";
                }

                return RedirectToAction("OrderDetails", new { orderId });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in CancelOrder: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while cancelling order.";
                return RedirectToAction("MyOrders");
            }
        }

        // GET: /Checkout/ContinueAsGuest
        [AllowAnonymous]
        [HttpGet]
        public IActionResult ContinueAsGuest()
        {
            try
            {
                var cartId = GetCartId();
                var cart = _cartRepository.GetCart(cartId);

                if (!cart.Items.Any())
                {
                    TempData["ErrorMessage"] = "Your cart is empty. Please add items before checkout.";
                    return RedirectToAction("Index", "Cart");
                }

                // Pre-fill with empty checkout view model
                var checkoutViewModel = new CheckoutViewModel();

                // Calculate order summary from dynamic SiteSettings
                var siteSettings = _siteSettingsService.GetSettings();
                var shippingCost = siteSettings.ShippingCost;
                var taxRate = siteSettings.TaxPercentage / 100m;
                var subtotal = cart.TotalPrice;
                var tax = subtotal * taxRate;
                var total = subtotal + shippingCost + tax;

                ViewBag.Cart = cart;
                ViewBag.Subtotal = subtotal;
                ViewBag.Shipping = shippingCost;
                ViewBag.Tax = tax;
                ViewBag.Total = total;
                ViewBag.CartItems = cart.Items;
                ViewBag.IsGuestCheckout = true;

                return View("Index", checkoutViewModel);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in ContinueAsGuest: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while loading guest checkout.";
                return RedirectToAction("Index", "Cart");
            }
        }

        // POST: /Checkout/GuestPlaceOrder
        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GuestPlaceOrder(CheckoutViewModel model)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    TempData["ErrorMessage"] = "Please fill in all required fields correctly.";
                    return RedirectToAction("ContinueAsGuest");
                }

                var cartId = GetCartId();
                var cart = _cartRepository.GetCart(cartId);

                if (!cart.Items.Any())
                {
                    TempData["ErrorMessage"] = "Your cart is empty.";
                    return RedirectToAction("Index", "Cart");
                }

                // Stock validation
                var insufficientStockItems = new List<string>();
                foreach (var item in cart.Items)
                {
                    var product = _productRepository.GetProductById(item.ProductId);
                    if (product == null || product.Quantity < item.Quantity)
                    {
                        insufficientStockItems.Add(item.ProductName);
                    }
                }

                if (insufficientStockItems.Any())
                {
                    TempData["ErrorMessage"] = $"The following items are no longer available: {string.Join(", ", insufficientStockItems)}";
                    return RedirectToAction("ContinueAsGuest");
                }

                // Generate order number
                var orderNumber = GenerateOrderNumber();

                var siteSettings = _siteSettingsService.GetSettings();
                var subtotal = cart.TotalPrice;
                var shippingCost = siteSettings.ShippingCost;
                var taxAmount = Math.Round(subtotal * (siteSettings.TaxPercentage / 100m), 2);

                // Create guest order
                var order = new Order
                {
                    CustomerId = "guest", // Mark as guest order
                    OrderNumber = orderNumber,
                    OrderDate = DateTime.Now,
                    Status = "Pending",
                    ShippingAddress = model.ShippingAddress,
                    PaymentMethod = model.PaymentMethod,
                    PaymentStatus = "Pending",
                    Shipping = shippingCost,
                    Tax = taxAmount,
                    CreatedAt = DateTime.Now,
                    UpdatedAt = DateTime.Now
                };

                var createdOrder = _orderRepository.CreateOrder(order, cart.Items.ToList());

                if (createdOrder == null)
                {
                    TempData["ErrorMessage"] = "Failed to create order. Please try again.";
                    return RedirectToAction("ContinueAsGuest");
                }

                // Update order with items and calculate total
                createdOrder = _orderRepository.GetOrderById(createdOrder.OrderId);

                // Send real-time notification to admin
                var guestName = !string.IsNullOrWhiteSpace(model.FirstName) || !string.IsNullOrWhiteSpace(model.LastName)
                    ? $"{model.FirstName} {model.LastName}".Trim()
                    : "Guest Customer";
                await SendOrderNotification(createdOrder, guestName);

                if (!string.IsNullOrWhiteSpace(model.Email))
                {
                    await SendOrderConfirmationEmail(createdOrder, model.Email.Trim(), guestName);
                }
                await SendAdminNewOrderEmail(createdOrder, guestName, model.Email ?? "", model.PhoneNumber ?? "");

                // Clear cart after successful order
                _cartRepository.ClearCart(cartId);

                // Store order ID in session for guest access
                HttpContext.Session.SetString($"GuestOrder_{createdOrder.OrderId}", createdOrder.OrderNumber);

                return RedirectToAction("ConfirmOrder", new { orderId = createdOrder.OrderId });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GuestPlaceOrder: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while placing your order. Please try again.";
                return RedirectToAction("ContinueAsGuest");
            }
        }

        // Helper method to generate order number
        private string GenerateOrderNumber()
        {
            var datePart = DateTime.Now.ToString("yyyyMMdd");
            var randomPart = new Random().Next(100000, 999999).ToString();
            return $"TRN-{datePart}-{randomPart}";
        }

        // Helper method to send order notification to admin
        private async Task SendOrderNotification(Order order, string customerName)
        {
            try
            {
                var orderTotal = order.Total > 0
                    ? order.Total
                    : (order.OrderItems?.Sum(oi => oi.Quantity * oi.UnitPrice) ?? 0);
                var itemCount = order.OrderItems?.Sum(oi => oi.Quantity) ?? 0;

                var notificationMessage = $"{customerName} placed an order worth Rs {orderTotal:N0} ({itemCount} {(itemCount == 1 ? "item" : "items")}).";

                var notificationData = new
                {
                    orderId = order.OrderId,
                    orderNumber = order.OrderNumber,
                    customerName = customerName,
                    orderDate = order.OrderDate.ToString("MMM dd, yyyy hh:mm tt"),
                    timestamp = order.OrderDate.ToString("o"),
                    totalAmount = orderTotal,
                    itemCount = itemCount,
                    status = order.Status,
                    message = notificationMessage
                };

                await _hubContext.Clients.Group("Admins").SendAsync("ReceiveOrderNotification", notificationData);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error sending order notification: {ex.Message}");
            }
        }

        private async Task SendOrderConfirmationEmail(Order order, string customerEmail, string customerName)
        {
            try
            {
                var settings = _siteSettingsService.GetSettings();
                var brandName = HtmlEncoder.Default.Encode(settings.BrandName);
                var currency = HtmlEncoder.Default.Encode(settings.CurrencySymbol);
                var deliveryDays = HtmlEncoder.Default.Encode(settings.DeliveryDaysText);
                var safeName = HtmlEncoder.Default.Encode(string.IsNullOrWhiteSpace(customerName) ? "Valued Customer" : customerName);
                var safeAddress = HtmlEncoder.Default.Encode(order.ShippingAddress ?? "");

                var itemsRows = new StringBuilder();
                if (order.OrderItems != null)
                {
                    foreach (var item in order.OrderItems)
                    {
                        var safeProduct = HtmlEncoder.Default.Encode(item.ProductName ?? "Item");
                        itemsRows.Append($@"
                            <tr>
                                <td style='padding: 8px 0; border-bottom: 1px solid #f1f3f5;'>{safeProduct} &times; {item.Quantity}</td>
                                <td style='padding: 8px 0; border-bottom: 1px solid #f1f3f5; text-align: right; font-weight: 600;'>{currency} {item.TotalPrice:N2}</td>
                            </tr>");
                    }
                }

                var subject = $"Order Confirmed #{order.OrderNumber} — {settings.BrandName}";
                var html = $@"
                <div style='font-family: Arial, Helvetica, sans-serif; max-width: 580px; margin: 0 auto; border: 1px solid #e5e7eb; border-radius: 10px; overflow: hidden;'>
                    <div style='background: #111827; color: #ffffff; padding: 24px; text-align: center;'>
                        <h2 style='margin: 0; letter-spacing: 3px;'>{brandName.ToUpperInvariant()}</h2>
                    </div>
                    <div style='padding: 28px 24px; color: #1f2937;'>
                        <h3 style='margin: 0 0 10px; color: #16a34a;'>We Received Your Order!</h3>
                        <p style='margin: 0 0 16px; line-height: 1.6; color: #4b5563;'>
                            Hi <strong>{safeName}</strong>,<br />
                            Thank you for shopping with <strong>{brandName}</strong>. We have received your order <strong>#{order.OrderNumber}</strong> and it is now being prepared. Your order will be delivered within <strong>{deliveryDays}</strong>.
                        </p>
                        <table style='width: 100%; border-collapse: collapse; margin: 16px 0; font-size: 14px;'>
                            {itemsRows}
                            <tr>
                                <td style='padding: 12px 0 0; font-weight: 700; font-size: 15px;'>Total</td>
                                <td style='padding: 12px 0 0; text-align: right; font-weight: 700; font-size: 15px; color: #111827;'>{currency} {order.Total:N2}</td>
                            </tr>
                        </table>
                        <p style='margin: 16px 0 0; font-size: 13px; color: #6b7280;'>
                            <strong>Shipping Address:</strong> {safeAddress}<br />
                            <strong>Payment Method:</strong> {HtmlEncoder.Default.Encode(order.PaymentMethod ?? "Cash on Delivery")}
                        </p>
                    </div>
                    <div style='background: #f9fafb; border-top: 1px solid #e5e7eb; padding: 14px 24px; text-align: center; font-size: 12px; color: #6b7280;'>
                        &copy; {DateTime.UtcNow.Year} {brandName}. Thank you for your order!
                    </div>
                </div>";

                await _emailSender.SendEmailAsync(customerEmail, subject, html);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error sending order confirmation email: {ex.Message}");
            }
        }

        private async Task SendAdminNewOrderEmail(Order order, string customerName, string customerEmail, string customerPhone)
        {
            try
            {
                var settings = _siteSettingsService.GetSettings();
                var adminEmail = settings.SmtpEmail;
                if (string.IsNullOrWhiteSpace(adminEmail)) return;

                var brandName = HtmlEncoder.Default.Encode(settings.BrandName);
                var currency = HtmlEncoder.Default.Encode(settings.CurrencySymbol);
                var safeName = HtmlEncoder.Default.Encode(string.IsNullOrWhiteSpace(customerName) ? "Customer" : customerName);
                var safeEmail = HtmlEncoder.Default.Encode(string.IsNullOrWhiteSpace(customerEmail) ? "N/A" : customerEmail);
                var safeAddress = HtmlEncoder.Default.Encode(order.ShippingAddress ?? "N/A");
                var safePayment = HtmlEncoder.Default.Encode(order.PaymentMethod ?? "Cash on Delivery");

                // Normalize Pakistani WhatsApp number
                var rawDigits = new string((customerPhone ?? "").Where(char.IsDigit).ToArray());
                if (rawDigits.StartsWith("0092")) rawDigits = rawDigits.Substring(2);
                else if (rawDigits.StartsWith("0") && rawDigits.Length >= 10) rawDigits = "92" + rawDigits.Substring(1);
                else if (rawDigits.StartsWith("3") && rawDigits.Length == 10) rawDigits = "92" + rawDigits;

                var displayPhone = !string.IsNullOrEmpty(rawDigits) && rawDigits.StartsWith("92")
                    ? "+" + rawDigits
                    : (string.IsNullOrWhiteSpace(customerPhone) ? "N/A" : HtmlEncoder.Default.Encode(customerPhone));
                var waHtml = !string.IsNullOrEmpty(rawDigits)
                    ? $"<a href='https://wa.me/{rawDigits}' style='color:#16a34a; text-decoration:none; font-weight:600;'>{displayPhone} (WhatsApp)</a>"
                    : "N/A";

                var inlineImages = new Dictionary<string, string>();
                var productRows = new StringBuilder();
                if (order.OrderItems != null)
                {
                    int idx = 0;
                    foreach (var item in order.OrderItems)
                    {
                        var safeProduct = HtmlEncoder.Default.Encode(item.ProductName ?? "Product");
                        string imgTag = "<div style='width:54px; height:54px; background:#f3f4f6; border-radius:8px; text-align:center; line-height:54px; color:#9ca3af; font-size:11px;'>Item</div>";

                        if (!string.IsNullOrWhiteSpace(item.ImagePath))
                        {
                            if (item.ImagePath.StartsWith("http", StringComparison.OrdinalIgnoreCase))
                            {
                                imgTag = $"<img src='{HtmlEncoder.Default.Encode(item.ImagePath)}' alt='{safeProduct}' width='54' height='54' style='display:block; width:54px; height:54px; object-fit:cover; border-radius:8px; border:1px solid #e5e7eb;' />";
                            }
                            else
                            {
                                var relativePath = item.ImagePath.TrimStart('~').TrimStart('/', '\\').Replace('/', Path.DirectorySeparatorChar);
                                var physicalPath = Path.Combine(_env.WebRootPath, relativePath);
                                if (System.IO.File.Exists(physicalPath))
                                {
                                    var cid = $"prod_{idx}";
                                    inlineImages[cid] = physicalPath;
                                    imgTag = $"<img src='cid:{cid}' alt='{safeProduct}' width='54' height='54' style='display:block; width:54px; height:54px; object-fit:cover; border-radius:8px; border:1px solid #e5e7eb;' />";
                                }
                            }
                        }

                        productRows.Append($@"
                        <tr>
                            <td style='padding:10px 8px 10px 0; border-bottom:1px solid #e5e7eb; width:62px; vertical-align:middle;'>{imgTag}</td>
                            <td style='padding:10px 8px; border-bottom:1px solid #e5e7eb; vertical-align:middle;'>
                                <div style='font-weight:700; color:#111827; font-size:14px; line-height:1.3;'>{safeProduct}</div>
                                <div style='font-size:12px; color:#6b7280; margin-top:3px;'>Qty: {item.Quantity} &times; {currency} {item.UnitPrice:N2}</div>
                            </td>
                            <td style='padding:10px 0 10px 8px; border-bottom:1px solid #e5e7eb; text-align:right; vertical-align:middle; white-space:nowrap; font-weight:700; font-size:14px; color:#111827;'>
                                {currency} {item.TotalPrice:N2}
                            </td>
                        </tr>");
                        idx++;
                    }
                }

                var subject = $"New Order #{order.OrderNumber} Received — {settings.BrandName}";
                var html = $@"
                <div style='font-family: Arial, Helvetica, sans-serif; max-width: 600px; width: 100%; margin: 0 auto; border: 1px solid #e5e7eb; border-radius: 10px; overflow: hidden; background: #ffffff;'>
                    <div style='background: #111827; color: #ffffff; padding: 20px 18px;'>
                        <h2 style='margin: 0; font-size: 18px; line-height: 1.3;'>New Order Received — #{order.OrderNumber}</h2>
                        <p style='margin: 6px 0 0; font-size: 12px; color: #d1d5db;'>{brandName} Admin Notification &bull; {order.OrderDate:MMM dd, yyyy hh:mm tt}</p>
                    </div>
                    <div style='padding: 18px; color: #1f2937;'>
                        <h3 style='margin: 0 0 10px; font-size: 15px; color: #111827;'>Customer Details</h3>
                        <table role='presentation' width='100%' cellspacing='0' cellpadding='0' style='width: 100%; border-collapse: collapse; margin-bottom: 18px; font-size: 13px; background: #f9fafb; border-radius: 8px;'>
                            <tr>
                                <td style='padding: 8px 10px; color: #6b7280; width: 115px; vertical-align: top;'><strong>Name:</strong></td>
                                <td style='padding: 8px 10px; word-break: break-word;'>{safeName}</td>
                            </tr>
                            <tr>
                                <td style='padding: 8px 10px; color: #6b7280; vertical-align: top;'><strong>Email:</strong></td>
                                <td style='padding: 8px 10px; word-break: break-all;'><a href='mailto:{safeEmail}' style='color:#0d6efd; text-decoration:none;'>{safeEmail}</a></td>
                            </tr>
                            <tr>
                                <td style='padding: 8px 10px; color: #6b7280; vertical-align: top;'><strong>WhatsApp:</strong></td>
                                <td style='padding: 8px 10px; word-break: break-word;'>{waHtml}</td>
                            </tr>
                            <tr>
                                <td style='padding: 8px 10px; color: #6b7280; vertical-align: top;'><strong>Payment:</strong></td>
                                <td style='padding: 8px 10px;'>{safePayment}</td>
                            </tr>
                            <tr>
                                <td style='padding: 8px 10px; color: #6b7280; vertical-align: top;'><strong>Address:</strong></td>
                                <td style='padding: 8px 10px; word-break: break-word;'>{safeAddress}</td>
                            </tr>
                        </table>

                        <h3 style='margin: 0 0 8px; font-size: 15px; color: #111827;'>Ordered Products</h3>
                        <table role='presentation' width='100%' cellspacing='0' cellpadding='0' style='width: 100%; border-collapse: collapse;'>
                            <thead>
                                <tr style='border-bottom: 2px solid #e5e7eb; font-size: 12px; color: #6b7280; text-transform: uppercase;'>
                                    <th style='padding: 8px 8px 8px 0; text-align: left;' colspan='2'>Item</th>
                                    <th style='padding: 8px 0 8px 8px; text-align: right;'>Total</th>
                                </tr>
                            </thead>
                            <tbody>
                                {productRows}
                            </tbody>
                        </table>

                        <table role='presentation' width='100%' cellspacing='0' cellpadding='0' style='width: 100%; border-collapse: collapse; margin-top: 14px; font-size: 13px;'>
                            <tr>
                                <td style='padding: 4px 0; color: #6b7280;'>Subtotal</td>
                                <td style='padding: 4px 0; text-align: right; white-space: nowrap;'>{currency} {order.SubTotal:N2}</td>
                            </tr>
                            <tr>
                                <td style='padding: 4px 0; color: #6b7280;'>Shipping</td>
                                <td style='padding: 4px 0; text-align: right; white-space: nowrap;'>{currency} {order.Shipping:N2}</td>
                            </tr>
                            <tr>
                                <td style='padding: 4px 0; color: #6b7280;'>Tax</td>
                                <td style='padding: 4px 0; text-align: right; white-space: nowrap;'>{currency} {order.Tax:N2}</td>
                            </tr>
                            <tr>
                                <td style='padding: 10px 0 0; border-top: 1px solid #e5e7eb; font-weight: 700; font-size: 15px; color: #111827;'>Grand Total</td>
                                <td style='padding: 10px 0 0; border-top: 1px solid #e5e7eb; text-align: right; white-space: nowrap; font-weight: 700; font-size: 16px; color: #16a34a;'>{currency} {order.Total:N2}</td>
                            </tr>
                        </table>
                    </div>
                </div>";

                await _emailSender.SendEmailWithInlineImagesAsync(adminEmail, subject, html, inlineImages);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error sending admin new order email: {ex.Message}");
            }
        }
    }
}