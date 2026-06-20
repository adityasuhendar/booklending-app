using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BookLendingApp.Models;
using BookLendingApp.Data;
using Microsoft.AspNetCore.Authorization;

namespace BookLendingApp.Controllers
{
    [Authorize] // Require authentication for all actions
    public class CategoriesController : Controller
    {
        private readonly BookLendingDbContext _context;

        public CategoriesController(BookLendingDbContext context)
        {
            _context = context;
        }

        // GET: Categories
        // Main categories page for users
        public async Task<IActionResult> Index()
        {
            try
            {
                Console.WriteLine($"=== CATEGORIES INDEX DEBUG ===");
                Console.WriteLine($"Current user: {User.Identity?.Name}");
                Console.WriteLine($"User roles: {string.Join(", ", User.Claims.Where(c => c.Type.Contains("role")).Select(c => c.Value))}");
                Console.WriteLine($"Current time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");

                var categories = await _context.Categories
                    .Include(c => c.BookCategories)
                    .ThenInclude(bc => bc.Book)
                    .OrderBy(c => c.Name)
                    .ToListAsync();

                Console.WriteLine($"Found {categories.Count} categories");
                foreach (var cat in categories)
                {
                    var bookCount = cat.BookCategories?.Count ?? 0;
                    Console.WriteLine($"  - {cat.Name}: {bookCount} books");
                }

                // Set ViewBag for user permissions
                ViewBag.IsAdmin = User.IsInRole("Admin") || User.IsInRole("Superadmin");
                ViewBag.CurrentUser = User.Identity?.Name;

                return View(categories);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading categories: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = "Failed to load categories.";
                return View(new List<Category>());
            }
        }

        // GET: Categories/Books/5
        // Show books in a specific category
        public async Task<IActionResult> Books(int id)
        {
            try
            {
                Console.WriteLine($"=== CATEGORY BOOKS DEBUG ===");
                Console.WriteLine($"Current user: {User.Identity?.Name}");
                Console.WriteLine($"Current time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"Loading books for category ID: {id}");

                var category = await _context.Categories
                    .Include(c => c.BookCategories)
                    .ThenInclude(bc => bc.Book)
                    .FirstOrDefaultAsync(c => c.CategoryId == id);

                if (category == null)
                {
                    Console.WriteLine($"Category not found: {id}");
                    TempData["ErrorMessage"] = "Category not found.";
                    return RedirectToAction("Index");
                }

                var books = category.BookCategories?.Select(bc => bc.Book).ToList() ?? new List<Book>();
                Console.WriteLine($"Found {books.Count} books in category '{category.Name}'");

                foreach (var book in books)
                {
                    Console.WriteLine($"  - {book.Title} (Qty: {book.Quantity}, Available: {book.Quantity > 0})");
                }

                ViewBag.CategoryName = category.Name;
                ViewBag.CategoryDescription = category.Description;
                ViewBag.CategoryId = category.CategoryId;
                ViewBag.IsAdmin = User.IsInRole("Admin") || User.IsInRole("Superadmin");

                return View(books);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading category books: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = "Failed to load books for this category.";
                return RedirectToAction("Index");
            }
        }

        // GET: Categories/Test - Debug method
        public IActionResult Test()
        {
            try
            {
                Console.WriteLine($"=== CATEGORIES TEST DEBUG ===");
                Console.WriteLine($"Current user: {User.Identity?.Name}");
                Console.WriteLine($"Current time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"Categories controller is working!");

                // Test database connection
                var categoryCount = _context.Categories.Count();
                Console.WriteLine($"Database connection OK - Found {categoryCount} categories");

                return Content($"✅ Categories controller is working!\n" +
                             $"👤 Current user: {User.Identity?.Name}\n" +
                             $"📅 Time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC\n" +
                             $"🏷️ Categories in DB: {categoryCount}");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in test: {ex.Message}");
                return Content($"❌ Error: {ex.Message}");
            }
        }

        // Admin-only actions - redirect to Admin controller
        [Authorize(Roles = "Admin,Superadmin")]
        public IActionResult Create()
        {
            Console.WriteLine($"Redirecting admin {User.Identity?.Name} to Admin/CreateCategory");
            return RedirectToAction("CreateCategory", "Admin");
        }

        [Authorize(Roles = "Admin,Superadmin")]
        public IActionResult Edit(int id)
        {
            Console.WriteLine($"Redirecting admin {User.Identity?.Name} to Admin/EditCategory/{id}");
            return RedirectToAction("EditCategory", "Admin", new { id = id });
        }

        [Authorize(Roles = "Admin,Superadmin")]
        public IActionResult Manage()
        {
            Console.WriteLine($"Redirecting admin {User.Identity?.Name} to Admin/CategoryManagement");
            return RedirectToAction("CategoryManagement", "Admin");
        }
    }
}