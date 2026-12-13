
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Trendora.Data;
using Trendora.Hubs;
using Trendora.Models;
using Trendora.Models.Interfaces;
using Trendora.Models.Repositories;
using Trendora.Services;

namespace Trendora
{
    public class Program
    {
        public static async Task Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);
            var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");

            builder.Services.AddDbContext<ApplicationDbContext>(options =>
                options.UseSqlServer(connectionString, sqlOptions =>
                    sqlOptions.EnableRetryOnFailure()));

            builder.Services.AddDatabaseDeveloperPageExceptionFilter();
            builder.Services.AddDistributedMemoryCache();
            builder.Services.AddSession(options =>
            {
                options.IdleTimeout = TimeSpan.FromMinutes(30);
                options.Cookie.HttpOnly = true;
                options.Cookie.IsEssential = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
            });

            builder.Services.AddHttpContextAccessor();
            builder.Services.AddIdentity<Customer, IdentityRole>(options =>
            {
                options.Password.RequireDigit = true;
                options.Password.RequiredLength = 6;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = false;

                options.SignIn.RequireConfirmedAccount = false;
                options.SignIn.RequireConfirmedEmail = false;
                options.SignIn.RequireConfirmedPhoneNumber = false;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.AllowedForNewUsers = true;
            })
            .AddEntityFrameworkStores<ApplicationDbContext>()
            .AddDefaultTokenProviders()
            .AddDefaultUI()
            .AddRoles<IdentityRole>();

            builder.Services.ConfigureApplicationCookie(options =>
            {
                options.LoginPath = "/Identity/Account/Login";
                options.AccessDeniedPath = "/Identity/Account/AccessDenied";
                options.LogoutPath = "/Identity/Account/Logout";
                options.Cookie.HttpOnly = true;
                options.ExpireTimeSpan = TimeSpan.FromDays(30);
                options.SlidingExpiration = true;
            });

            builder.Services.AddSingleton<ISiteSettingsService, SiteSettingsService>();
            builder.Services.AddTransient<IEmailSender, RealEmailSender>();
            builder.Services.AddTransient<IRichEmailSender, RealEmailSender>();
            builder.Services.AddAuthorization();
            builder.Services.AddScoped<IProductRepository, ProductRepository>();
            builder.Services.AddScoped<ICategoryRepository, CategoryRepository>();
            builder.Services.AddScoped<ICustomerRepository, CustomerRepository>();
            builder.Services.AddScoped<ICartRepository, CartRepository>();
            builder.Services.AddScoped<IOrderRepository, OrderRepository>();
            builder.Services.AddScoped<IDbConnectionFactory, SqlConnectionFactory>();

            // ADD SIGNALR ONCE HERE:
            builder.Services.AddSignalR();

            builder.Services.AddControllersWithViews();
            builder.Services.AddRazorPages();
            builder.Services.AddResponseCompression(options =>
            {
                options.EnableForHttps = true;
            });
            builder.Services.Configure<ForwardedHeadersOptions>(options =>
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
                options.KnownNetworks.Clear();
                options.KnownProxies.Clear();
            });

            var app = builder.Build();

            app.UseForwardedHeaders();

            if (app.Environment.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
                app.UseMigrationsEndPoint();
            }
            else
            {
                app.UseExceptionHandler("/Home/Index");
                app.UseHsts();
            }

            // Security headers for production deployment
            app.Use(async (context, next) =>
            {
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
                context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
                await next();
            });

            app.UseResponseCompression();
            app.UseHttpsRedirection();
            app.UseStaticFiles(new StaticFileOptions
            {
                OnPrepareResponse = ctx =>
                {
                    if (!app.Environment.IsDevelopment())
                    {
                        ctx.Context.Response.Headers["Cache-Control"] = "public,max-age=604800";
                    }
                }
            });
            app.UseRouting();
            app.UseSession();
            app.UseAuthentication();
            app.UseAuthorization();

            using (var scope = app.Services.CreateScope())
            {
                try
                {
                    var dbContext = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                    await dbContext.Database.MigrateAsync();
                    await CreateRoles(scope.ServiceProvider);
                    await CreateAdminUser(scope.ServiceProvider);
                    await SeedCatalogData(scope.ServiceProvider);
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Seeding error: {ex.Message}");
                }
            }

            app.MapRazorPages();
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}");

            // ADD HUB MAPPING:
            app.MapHub<NotificationHub>("/notificationHub");

            app.Run();
        }

        private static async Task CreateRoles(IServiceProvider serviceProvider)
        {
            var roleManager = serviceProvider.GetRequiredService<RoleManager<IdentityRole>>();
            string[] roles = { "Admin", "User" };

            foreach (var role in roles)
            {
                if (!await roleManager.RoleExistsAsync(role))
                {
                    await roleManager.CreateAsync(new IdentityRole(role));
                    Console.WriteLine($"Created role: {role}");
                }
            }
        }

        private static async Task CreateAdminUser(IServiceProvider serviceProvider)
        {
            var userManager = serviceProvider.GetRequiredService<UserManager<Customer>>();

            // If any Admin user already exists (even with a custom updated email), don't recreate the default admin
            var existingAdmins = await userManager.GetUsersInRoleAsync("Admin");
            if (existingAdmins.Any())
            {
                return;
            }

            string adminEmail = "admin@trendora.com";
            string adminPassword = "Admin123!";

            var adminUser = await userManager.FindByEmailAsync(adminEmail);

            if (adminUser == null)
            {
                var user = new Customer
                {
                    UserName = adminEmail,
                    Email = adminEmail,
                    EmailConfirmed = true
                };

                var result = await userManager.CreateAsync(user, adminPassword);

                if (result.Succeeded)
                {
                    await userManager.AddToRoleAsync(user, "Admin");
                    Console.WriteLine("Admin user created successfully.");
                }
                else
                {
                    Console.WriteLine("Admin creation failed:");
                    foreach (var error in result.Errors)
                    {
                        Console.WriteLine($" - {error.Description}");
                    }
                }
            }
            else
            {
                if (!await userManager.IsInRoleAsync(adminUser, "Admin"))
                {
                    await userManager.AddToRoleAsync(adminUser, "Admin");
                }
            }
        }

        private static async Task SeedCatalogData(IServiceProvider serviceProvider)
        {
            var db = serviceProvider.GetRequiredService<ApplicationDbContext>();

            // Only seed when store has fewer than 5 products so Admin edits/deletes are always respected
            if (await db.Products.CountAsync() >= 5)
            {
                return;
            }

            var categorySeeds = new List<Category>
            {
                new Category
                {
                    Name = "Men's Fashion",
                    Description = "Modern shirts, jackets, denim, and tailored essentials for men.",
                    IsActive = true,
                    IsNew = true,
                    IsSale = false,
                    ImagePath = "https://images.unsplash.com/photo-1516257984-b1b4d707412e?auto=format&fit=crop&w=800&q=80"
                },
                new Category
                {
                    Name = "Women's Fashion",
                    Description = "Elegant dresses, tops, coats, and everyday styles for women.",
                    IsActive = true,
                    IsNew = true,
                    IsSale = true,
                    ImagePath = "https://images.unsplash.com/photo-1483985988355-763728e1935b?auto=format&fit=crop&w=800&q=80"
                },
                new Category
                {
                    Name = "Footwear",
                    Description = "Sneakers, running shoes, loafers, and boots for every step.",
                    IsActive = true,
                    IsNew = false,
                    IsSale = true,
                    ImagePath = "https://images.unsplash.com/photo-1542291026-7eec264c27ff?auto=format&fit=crop&w=800&q=80"
                },
                new Category
                {
                    Name = "Watches & Accessories",
                    Description = "Classic watches, sunglasses, leather bags, and stylish accents.",
                    IsActive = true,
                    IsNew = true,
                    IsSale = false,
                    ImagePath = "https://images.unsplash.com/photo-1523275335684-37898b6baf30?auto=format&fit=crop&w=800&q=80"
                },
                new Category
                {
                    Name = "Sportswear",
                    Description = "Breathable activewear, hoodies, and performance gear.",
                    IsActive = true,
                    IsNew = false,
                    IsSale = true,
                    ImagePath = "https://images.unsplash.com/photo-1517836357463-d25dfeac3438?auto=format&fit=crop&w=800&q=80"
                }
            };

            var categoryMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (var cat in categorySeeds)
            {
                var existing = await db.Categories.FirstOrDefaultAsync(c => c.Name == cat.Name);
                if (existing == null)
                {
                    db.Categories.Add(cat);
                    await db.SaveChangesAsync();
                    categoryMap[cat.Name] = cat.CategoryId;
                }
                else
                {
                    categoryMap[cat.Name] = existing.CategoryId;
                }
            }

            var productSeeds = new List<Product>
            {
                // 1. Men's Fashion (5)
                new Product { Name = "Classic Cotton Oxford Shirt", CategoryId = categoryMap["Men's Fashion"], Brand = "Zara", Price = 3200, OriginalPrice = 4000, Color = "White", Gender = "Men", Rating = 4.6m, Quantity = 35, Size = "S, M, L, XL", IsNew = false, IsSale = true, Description = "Crisp breathable 100% cotton Oxford shirt tailored for smart casual wear.", ImagePath = "https://images.unsplash.com/photo-1596755094514-f87e34085b2c?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Slim Fit Raw Denim Jeans", CategoryId = categoryMap["Men's Fashion"], Brand = "Levi's", Price = 4800, OriginalPrice = 4800, Color = "Navy", Gender = "Men", Rating = 4.8m, Quantity = 28, Size = "M, L, XL, XXL", IsNew = true, IsSale = false, Description = "Durable stretch selvedge denim crafted for all-day comfort and timeless style.", ImagePath = "https://images.unsplash.com/photo-1542272604-787c3835535d?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Urban Bomber Jacket", CategoryId = categoryMap["Men's Fashion"], Brand = "Hugo", Price = 6500, OriginalPrice = 8200, Color = "Black", Gender = "Men", Rating = 4.7m, Quantity = 18, Size = "M, L, XL", IsNew = false, IsSale = true, Description = "Lightweight water-resistant bomber jacket with ribbed cuffs and side pockets.", ImagePath = "https://images.unsplash.com/photo-1551028719-00167b16eac5?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Essential Pique Polo Tee", CategoryId = categoryMap["Men's Fashion"], Brand = "Polo Club", Price = 2400, OriginalPrice = 2400, Color = "Olive", Gender = "Men", Rating = 4.4m, Quantity = 45, Size = "S, M, L, XL, XXL", IsNew = false, IsSale = false, Description = "Soft combed cotton pique polo with classic two-button placket.", ImagePath = "https://images.unsplash.com/photo-1586363104862-3a5e2ab60d99?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Tailored Chino Trousers", CategoryId = categoryMap["Men's Fashion"], Brand = "H&M", Price = 3600, OriginalPrice = 3600, Color = "Beige", Gender = "Men", Rating = 4.5m, Quantity = 30, Size = "S, M, L, XL", IsNew = true, IsSale = false, Description = "Versatile slim-tapered chinos made from soft stretch twill fabric.", ImagePath = "https://images.unsplash.com/photo-1473966968600-fa801b869a1a?auto=format&fit=crop&w=700&q=80" },

                // 2. Women's Fashion (5)
                new Product { Name = "Floral Midi Summer Dress", CategoryId = categoryMap["Women's Fashion"], Brand = "Zara", Price = 5200, OriginalPrice = 6500, Color = "Red", Gender = "Women", Rating = 4.9m, Quantity = 22, Size = "XS, S, M, L", IsNew = false, IsSale = true, Description = "Flowy printed midi dress with flattering waist tie and airy silhouette.", ImagePath = "https://images.unsplash.com/photo-1572804013309-59a88b7e92f1?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Belted Trench Overcoat", CategoryId = categoryMap["Women's Fashion"], Brand = "Mango", Price = 8900, OriginalPrice = 8900, Color = "Beige", Gender = "Women", Rating = 4.8m, Quantity = 15, Size = "S, M, L, XL", IsNew = true, IsSale = false, Description = "Timeless double-breasted trench coat with storm flap and waist belt.", ImagePath = "https://images.unsplash.com/photo-1539533018447-63fcce2678e3?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Soft Knit Turtleneck Sweater", CategoryId = categoryMap["Women's Fashion"], Brand = "H&M", Price = 3400, OriginalPrice = 4200, Color = "Pink", Gender = "Women", Rating = 4.6m, Quantity = 32, Size = "XS, S, M, L", IsNew = false, IsSale = true, Description = "Cozy ribbed knit sweater designed for warm layering in cool weather.", ImagePath = "https://images.unsplash.com/photo-1576566588028-4147f3842f27?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Embroidered Linen Kurta", CategoryId = categoryMap["Women's Fashion"], Brand = "Khaadi", Price = 4100, OriginalPrice = 4100, Color = "Maroon", Gender = "Women", Rating = 4.7m, Quantity = 25, Size = "S, M, L, XL", IsNew = true, IsSale = false, Description = "Artisanal embroidered linen kurta blending traditional craft with modern cut.", ImagePath = "https://images.unsplash.com/photo-1515886657613-9f3515b0c78f?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "High-Waist Wide Leg Pants", CategoryId = categoryMap["Women's Fashion"], Brand = "Mango", Price = 3800, OriginalPrice = 3800, Color = "Black", Gender = "Women", Rating = 4.5m, Quantity = 27, Size = "XS, S, M, L, XL", IsNew = false, IsSale = false, Description = "Structured high-waist trousers with effortless drape for office or evening.", ImagePath = "https://images.unsplash.com/photo-1509631179647-0177331693ae?auto=format&fit=crop&w=700&q=80" },

                // 3. Footwear (5)
                new Product { Name = "Air Runner Street Sneakers", CategoryId = categoryMap["Footwear"], Brand = "Nike", Price = 9500, OriginalPrice = 11500, Color = "Red", Gender = "Unisex", Rating = 4.9m, Quantity = 20, Size = "40, 41, 42, 43, 44", IsNew = false, IsSale = true, Description = "Responsive cushioned midsole sneakers built for street style and daily comfort.", ImagePath = "https://images.unsplash.com/photo-1542291026-7eec264c27ff?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "CloudBoost Running Shoes", CategoryId = categoryMap["Footwear"], Brand = "Adidas", Price = 8800, OriginalPrice = 8800, Color = "White", Gender = "Unisex", Rating = 4.8m, Quantity = 24, Size = "39, 40, 41, 42, 43", IsNew = true, IsSale = false, Description = "Ultralight engineered mesh running shoes with high-return energy foam.", ImagePath = "https://images.unsplash.com/photo-1560769629-975ec94e6a86?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Classic Leather Chelsea Boots", CategoryId = categoryMap["Footwear"], Brand = "Timberland", Price = 11200, OriginalPrice = 13000, Color = "Brown", Gender = "Men", Rating = 4.7m, Quantity = 14, Size = "41, 42, 43, 44", IsNew = false, IsSale = true, Description = "Full-grain leather slip-on Chelsea boots with durable rubber lug outsole.", ImagePath = "https://images.unsplash.com/photo-1638247025967-b4e38f787b76?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Retro Court Low Sneakers", CategoryId = categoryMap["Footwear"], Brand = "Puma", Price = 7200, OriginalPrice = 7200, Color = "Black", Gender = "Unisex", Rating = 4.5m, Quantity = 30, Size = "38, 39, 40, 41, 42", IsNew = false, IsSale = false, Description = "Minimalist court-inspired low-top sneakers with padded collar.", ImagePath = "https://images.unsplash.com/photo-1525966222134-fcfa99b8ae77?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Velocity Trail Trainers", CategoryId = categoryMap["Footwear"], Brand = "New Balance", Price = 9100, OriginalPrice = 9100, Color = "Gray", Gender = "Unisex", Rating = 4.6m, Quantity = 19, Size = "40, 41, 42, 43", IsNew = true, IsSale = false, Description = "All-terrain cushioned trainers with grippy outsole and breathable upper.", ImagePath = "https://images.unsplash.com/photo-1539185441755-769473a23570?auto=format&fit=crop&w=700&q=80" },

                // 4. Watches & Accessories (5)
                new Product { Name = "Minimalist Chronograph Watch", CategoryId = categoryMap["Watches & Accessories"], Brand = "Fossil", Price = 12500, OriginalPrice = 14900, Color = "Black", Gender = "Men", Rating = 4.9m, Quantity = 16, Size = "One Size", IsNew = false, IsSale = true, Description = "Stainless steel chronograph timepiece with genuine leather strap and quartz movement.", ImagePath = "https://images.unsplash.com/photo-1524592094714-0f0654e20314?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Classic Aviator Sunglasses", CategoryId = categoryMap["Watches & Accessories"], Brand = "Ray-Ban", Price = 5400, OriginalPrice = 5400, Color = "Gold", Gender = "Unisex", Rating = 4.8m, Quantity = 40, Size = "One Size", IsNew = true, IsSale = false, Description = "UV400 polarized aviator sunglasses with lightweight metal frame.", ImagePath = "https://images.unsplash.com/photo-1511499767150-a48a237f0083?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Structured Leather Tote Bag", CategoryId = categoryMap["Watches & Accessories"], Brand = "Michael Kors", Price = 10800, OriginalPrice = 12500, Color = "Brown", Gender = "Women", Rating = 4.7m, Quantity = 12, Size = "One Size", IsNew = false, IsSale = true, Description = "Spacious everyday leather tote with laptop sleeve and gold-tone hardware.", ImagePath = "https://images.unsplash.com/photo-1584917865442-de89df76afd3?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Heritage Steel Analog Watch", CategoryId = categoryMap["Watches & Accessories"], Brand = "Tissot", Price = 15500, OriginalPrice = 15500, Color = "Silver", Gender = "Unisex", Rating = 4.9m, Quantity = 10, Size = "One Size", IsNew = true, IsSale = false, Description = "Sapphire crystal dial with brushed steel bracelet and water resistance.", ImagePath = "https://images.unsplash.com/photo-1522312346375-d1a52e2b99b3?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Vintage Digital Sport Watch", CategoryId = categoryMap["Watches & Accessories"], Brand = "Casio", Price = 4200, OriginalPrice = 4200, Color = "Silver", Gender = "Unisex", Rating = 4.6m, Quantity = 35, Size = "One Size", IsNew = false, IsSale = false, Description = "Iconic retro stainless steel digital watch with stopwatch and LED light.", ImagePath = "https://images.unsplash.com/photo-1523275335684-37898b6baf30?auto=format&fit=crop&w=700&q=80" },

                // 5. Sportswear (5)
                new Product { Name = "Dri-Fit Performance Training Tee", CategoryId = categoryMap["Sportswear"], Brand = "Nike", Price = 2800, OriginalPrice = 3400, Color = "Blue", Gender = "Unisex", Rating = 4.7m, Quantity = 50, Size = "S, M, L, XL", IsNew = false, IsSale = true, Description = "Sweat-wicking athletic jersey designed to keep you cool during intense workouts.", ImagePath = "https://images.unsplash.com/photo-1521572163474-6864f9cf17ab?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Fleece Zip-Up Athletic Hoodie", CategoryId = categoryMap["Sportswear"], Brand = "Adidas", Price = 5100, OriginalPrice = 5100, Color = "Gray", Gender = "Unisex", Rating = 4.8m, Quantity = 26, Size = "S, M, L, XL, XXL", IsNew = true, IsSale = false, Description = "Brushed fleece full-zip hoodie with adjustable drawstring hood and front pockets.", ImagePath = "https://images.unsplash.com/photo-1556821840-3a63f95609a7?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Flex Pro Training Joggers", CategoryId = categoryMap["Sportswear"], Brand = "Under Armour", Price = 4300, OriginalPrice = 5200, Color = "Black", Gender = "Men", Rating = 4.6m, Quantity = 34, Size = "S, M, L, XL", IsNew = false, IsSale = true, Description = "Four-way stretch tapered joggers with zippered pockets for gym or travel.", ImagePath = "https://images.unsplash.com/photo-1552902865-b72c031ac5ea?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Active Stretch Gym Leggings", CategoryId = categoryMap["Sportswear"], Brand = "Puma", Price = 3500, OriginalPrice = 3500, Color = "Green", Gender = "Women", Rating = 4.7m, Quantity = 29, Size = "XS, S, M, L", IsNew = true, IsSale = false, Description = "High-rise sculpting leggings with squat-proof fabric and side phone pocket.", ImagePath = "https://images.unsplash.com/photo-1506629082955-511b1aa562c8?auto=format&fit=crop&w=700&q=80" },
                new Product { Name = "Junior All-Star Tracksuit Set", CategoryId = categoryMap["Sportswear"], Brand = "Carter's", Price = 3900, OriginalPrice = 3900, Color = "Yellow", Gender = "Kids", Rating = 4.5m, Quantity = 22, Size = "XS, S, M", IsNew = false, IsSale = false, Description = "Soft cotton-blend two-piece tracksuit built for active kids and everyday play.", ImagePath = "https://images.unsplash.com/photo-1519238263530-99bdd11df2ea?auto=format&fit=crop&w=700&q=80" }
            };

            foreach (var prod in productSeeds)
            {
                var exists = await db.Products.AnyAsync(p => p.Name == prod.Name);
                if (!exists)
                {
                    db.Products.Add(prod);
                }
            }

            await db.SaveChangesAsync();
            Console.WriteLine("Seeded 5 categories and 25 sample products.");
        }
    }


}