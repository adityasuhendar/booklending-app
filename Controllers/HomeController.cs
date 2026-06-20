using System;
using System.Linq;
using System.Diagnostics;
using BookLendingApp.Models;
using BookLendingApp.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookLendingApp.Controllers
{
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;
        private readonly BookLendingDbContext _context;

        public HomeController(ILogger<HomeController> logger, BookLendingDbContext context)
        {
            _logger = logger;
            _context = context;
        }

        /// <summary>
        /// 🔧 PROFESSIONAL: Index with Admin auto-redirect to Transactions
        /// </summary>
        public IActionResult Index()
        {
            try
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"🏠 HOME INDEX REQUEST");
                Console.WriteLine($"📅 Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"👤 User: {currentUser}");
                Console.WriteLine($"🔐 Authenticated: {User.Identity?.IsAuthenticated}");
                Console.WriteLine($"📋 Roles: {string.Join(", ", User.Claims.Where(c => c.Type.Contains("role")).Select(c => c.Value))}");

                // 🔧 PROFESSIONAL: Auto-redirect Admin to Transactions Dashboard
                if (User.IsInRole("Admin") || User.IsInRole("Superadmin"))
                {
                    Console.WriteLine($"🎯 ADMIN DETECTED: Redirecting to Transactions Dashboard");
                    Console.WriteLine($"   From: Home/Index");
                    Console.WriteLine($"   To: Admin/Dashboard");
                    Console.WriteLine($"   Reason: Professional admin experience - no home page");

                    _logger.LogInformation("🎯 Admin {User} auto-redirected from Home to Transactions at {Time} UTC", 
                        currentUser, currentTime);

                    return RedirectToAction("Dashboard", "Admin");
                }

                Console.WriteLine($"✅ REGULAR USER: Loading Home page with featured books");

                // Regular users see home page with featured books
                var featuredBooks = _context.Books
                    .OrderByDescending(b => b.CreatedDate)
                    .Take(3)
                    .Include(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                    .ToList();

                Console.WriteLine($"📚 Featured books loaded: {featuredBooks.Count}");
                foreach (var book in featuredBooks)
                {
                    Console.WriteLine($"   - {book.Title} by {book.Author} (Created: {book.CreatedDate:yyyy-MM-dd})");
                }

                _logger.LogInformation("🏠 Home page loaded for user {User} with {Count} featured books at {Time} UTC", 
                    currentUser, featuredBooks.Count, currentTime);

                return View(featuredBooks);
            }
            catch (Exception ex)
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"❌ ERROR in Home/Index:");
                Console.WriteLine($"   User: {currentUser}");
                Console.WriteLine($"   Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"   Message: {ex.Message}");
                Console.WriteLine($"   Type: {ex.GetType().Name}");

                _logger.LogError(ex, "❌ Error loading books for home page for user {User} at {Time} UTC", 
                    currentUser, currentTime);

                // Return empty list on error
                return View(new List<Book>());
            }
        }

        /// <summary>
        /// 🔧 PROFESSIONAL: Privacy page with admin redirect check
        /// </summary>
        public IActionResult Privacy()
        {
            try
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"📄 PRIVACY PAGE REQUEST");
                Console.WriteLine($"📅 Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"👤 User: {currentUser}");

                // 🔧 OPTIONAL: You can also redirect admin from Privacy if needed
                // Uncomment if you want admin to be redirected from Privacy page too
                /*
                if (User.IsInRole("Admin") || User.IsInRole("Superadmin"))
                {
                    Console.WriteLine($"🎯 ADMIN DETECTED: Redirecting from Privacy to Transactions");
                    return RedirectToAction("Dashboard", "Admin");
                }
                */

                _logger.LogInformation("📄 Privacy page accessed by user {User} at {Time} UTC", 
                    currentUser, currentTime);

                return View();
            }
            catch (Exception ex)
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"❌ ERROR in Privacy page:");
                Console.WriteLine($"   User: {currentUser}");
                Console.WriteLine($"   Message: {ex.Message}");

                _logger.LogError(ex, "❌ Error loading privacy page for user {User} at {Time} UTC", 
                    currentUser, currentTime);

                return View();
            }
        }

        /// <summary>
        /// 🔧 PROFESSIONAL: Error page with admin context
        /// </summary>
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        public IActionResult Error()
        {
            try
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";
                var requestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier;

                Console.WriteLine($"⚠️ ERROR PAGE REQUEST");
                Console.WriteLine($"📅 Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"👤 User: {currentUser}");
                Console.WriteLine($"🆔 Request ID: {requestId}");
                Console.WriteLine($"🔐 Is Admin: {User.IsInRole("Admin") || User.IsInRole("Superadmin")}");

                _logger.LogWarning("⚠️ Error page accessed by user {User} with RequestId {RequestId} at {Time} UTC", 
                    currentUser, requestId, currentTime);

                var errorModel = new ErrorViewModel { RequestId = requestId };

                // 🔧 PROFESSIONAL: Add admin context to error model if needed
                ViewBag.IsAdmin = User.IsInRole("Admin") || User.IsInRole("Superadmin");
                ViewBag.CurrentUser = currentUser;
                ViewBag.CurrentTime = currentTime.ToString("yyyy-MM-dd HH:mm:ss") + " UTC";

                return View(errorModel);
            }
            catch (Exception ex)
            {
                // Fallback error handling
                Console.WriteLine($"❌ CRITICAL ERROR in Error page: {ex.Message}");
                _logger.LogCritical(ex, "❌ Critical error in Error page");

                return View(new ErrorViewModel { RequestId = "CRITICAL_ERROR" });
            }
        }

        /// <summary>
        /// 🔧 PROFESSIONAL: About page (optional)
        /// </summary>
        public IActionResult About()
        {
            try
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"ℹ️ ABOUT PAGE REQUEST");
                Console.WriteLine($"📅 Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"👤 User: {currentUser}");

                // Admin context for About page
                ViewBag.IsAdmin = User.IsInRole("Admin") || User.IsInRole("Superadmin");
                ViewBag.CurrentUser = currentUser;
                ViewBag.ServerTime = currentTime.ToString("yyyy-MM-dd HH:mm:ss") + " UTC";

                _logger.LogInformation("ℹ️ About page accessed by user {User} at {Time} UTC", 
                    currentUser, currentTime);

                return View();
            }
            catch (Exception ex)
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"❌ ERROR in About page: {ex.Message}");
                _logger.LogError(ex, "❌ Error loading about page for user {User} at {Time} UTC", 
                    currentUser, currentTime);

                return RedirectToAction("Error");
            }
        }

        /// <summary>
        /// 🔧 PROFESSIONAL: Contact page (optional) 
        /// </summary>
        public IActionResult Contact()
        {
            try
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"📞 CONTACT PAGE REQUEST");
                Console.WriteLine($"📅 Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"👤 User: {currentUser}");

                // Admin context for Contact page
                ViewBag.IsAdmin = User.IsInRole("Admin") || User.IsInRole("Superadmin");
                ViewBag.CurrentUser = currentUser;

                _logger.LogInformation("📞 Contact page accessed by user {User} at {Time} UTC", 
                    currentUser, currentTime);

                return View();
            }
            catch (Exception ex)
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"❌ ERROR in Contact page: {ex.Message}");
                _logger.LogError(ex, "❌ Error loading contact page for user {User} at {Time} UTC", 
                    currentUser, currentTime);

                return RedirectToAction("Error");
            }
        }
    }
}