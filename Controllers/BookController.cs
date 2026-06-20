using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BookLendingApp.Data;
using BookLendingApp.Models;
using BookLendingApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BookLendingApp.Controllers
{
    [Authorize]
    public class BooksController : Controller
    {
        private readonly BookLendingDbContext _context;
        private readonly BookService _bookService;
        private readonly IWebHostEnvironment _environment;

        public BooksController(BookLendingDbContext context, BookService bookService, IWebHostEnvironment environment)
        {
            _context = context;
            _bookService = bookService;
            _environment = environment;
        }

        // GET: Books - Available to all authenticated users
        public async Task<IActionResult> Index(string titleFilter, string authorFilter, int categoryFilter = 0, int page = 1)
        {
            int pageSize = 9; // Books per page
            ViewData["TitleFilter"] = titleFilter;
            ViewData["AuthorFilter"] = authorFilter;
            ViewData["CategoryFilter"] = categoryFilter;

            // Get categories for filter dropdown
            var categories = await _context.Categories.ToListAsync();
            ViewBag.Categories = categories;

            // Get filtered books
            var books = await _bookService.GetFilteredBooksAsync(titleFilter, authorFilter, categoryFilter, page, pageSize);
            ViewBag.CurrentPage = page;
            ViewBag.TotalPages = books.TotalPages;

            return View(books.Books);
        }

        // GET: Books/Details/5 - Available to all authenticated users
        public async Task<IActionResult> Details(int id)
        {
            var book = await _bookService.GetBookByIdAsync(id);
            if (book == null)
            {
                return NotFound();
            }

            var categories = await _context.BookCategories
                .Where(bc => bc.BookId == id)
                .Include(bc => bc.Category)
                .Select(bc => bc.Category)
                .ToListAsync();

            ViewBag.Categories = categories;
            ViewBag.AvailableQuantity = book.Quantity;

            return View(book);
        }

        // GET: Books/Create - Admin and Superadmin only
        [Authorize(Roles = "Admin,Superadmin")]
        public IActionResult Create()
        {
            ViewData["Categories"] = new SelectList(_context.Categories, "CategoryId", "Name");
            return View();
        }

        // POST: Books/Create - Admin and Superadmin only
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,Superadmin")]
        public async Task<IActionResult> Create(Book book, IFormFile coverImage, List<int> selectedCategories)
        {
            // 🔒 Remove RowVersion validation for create operation
            ModelState.Remove("RowVersion");

            Console.WriteLine($"=== CREATE BOOK CONTROLLER ===");
            Console.WriteLine($"📅 Time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"👤 User: {User.Identity?.Name}");
            Console.WriteLine($"📚 Book Title: {book.Title}");
            Console.WriteLine($"🖼️ coverImage: {(coverImage == null ? "NULL" : $"{coverImage.FileName} ({coverImage.Length} bytes)")}");
            Console.WriteLine($"📝 ModelState.IsValid: {ModelState.IsValid}");

            if (!ModelState.IsValid)
            {
                Console.WriteLine("❌ ModelState errors:");
                foreach (var kvp in ModelState.Where(x => x.Value.Errors.Any()))
                {
                    Console.WriteLine($"   {kvp.Key}: {string.Join(", ", kvp.Value.Errors.Select(e => e.ErrorMessage))}");
                }
            }

            if (ModelState.IsValid)
            {
                try
                {
                    await _bookService.AddBookAsync(book, coverImage, selectedCategories);
                    Console.WriteLine($"✅ Book '{book.Title}' created successfully");
                    TempData["SuccessMessage"] = "Book added successfully!";
                    return RedirectToAction(nameof(Index));
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Error creating book: {ex.Message}");
                    ModelState.AddModelError("", $"Error adding book: {ex.Message}");
                }
            }

            ViewData["Categories"] = new SelectList(_context.Categories, "CategoryId", "Name", selectedCategories);
            return View(book);
        }

        // GET: Books/Edit/5 - Admin and Superadmin only
        [Authorize(Roles = "Admin,Superadmin")]
        public async Task<IActionResult> Edit(int id)
        {
            var book = await _bookService.GetBookByIdAsync(id);
            if (book == null)
            {
                return NotFound();
            }

            // Get selected categories
            var bookCategories = await _context.BookCategories
                .Where(bc => bc.BookId == id)
                .Select(bc => bc.CategoryId)
                .ToListAsync();

            ViewData["Categories"] = new SelectList(_context.Categories, "CategoryId", "Name");
            ViewData["SelectedCategories"] = bookCategories;

            return View(book);
        }

        // POST: Books/Edit/5 - Admin and Superadmin only
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,Superadmin")]
        public async Task<IActionResult> Edit(int id, Book book, IFormFile coverImage, List<int> selectedCategories)
        {
            if (id != book.BookId)
            {
                return NotFound();
            }

            Console.WriteLine($"=== EDIT BOOK CONTROLLER ===");
            Console.WriteLine($"📅 Time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"👤 User: {User.Identity?.Name}");
            Console.WriteLine($"📚 Book ID: {id}");
            Console.WriteLine($"🖼️ coverImage: {(coverImage == null ? "NULL" : $"{coverImage.FileName} ({coverImage.Length} bytes)")}");
            Console.WriteLine($"🖼️ book.CoverImagePath: {book.CoverImagePath ?? "null"}");

            // 🔧 CRITICAL: Remove validations that shouldn't be required
            if (coverImage == null || coverImage.Length == 0)
            {
                Console.WriteLine("🔧 No new image uploaded, removing coverImage validation...");
                ModelState.Remove("coverImage");
                ModelState.Remove("CoverImage");
            }

            // 🔒 CRITICAL: Remove RowVersion validation - it's auto-managed
            ModelState.Remove("RowVersion");

            Console.WriteLine($"📝 ModelState.IsValid: {ModelState.IsValid}");
            if (!ModelState.IsValid)
            {
                Console.WriteLine("❌ ModelState errors:");
                foreach (var kvp in ModelState.Where(x => x.Value.Errors.Any()))
                {
                    Console.WriteLine($"   {kvp.Key}: {string.Join(", ", kvp.Value.Errors.Select(e => e.ErrorMessage))}");
                }

                ViewData["Categories"] = new SelectList(_context.Categories, "CategoryId", "Name", selectedCategories);
                return View(book);
            }

            try
            {
                await _bookService.UpdateBookAsync(book, coverImage, selectedCategories);
                Console.WriteLine($"✅ Book updated successfully via service");
                TempData["SuccessMessage"] = "Book updated successfully!";
                return RedirectToAction(nameof(Index));
            }
            catch (DbUpdateConcurrencyException ex)
            {
                Console.WriteLine($"⚠️ Concurrency conflict detected: {ex.Message}");
                TempData["ErrorMessage"] = "Book was modified by another user. Please refresh and try again.";
                return RedirectToAction(nameof(Edit), new { id = book.BookId });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error updating book via service: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                ModelState.AddModelError("", $"Error updating book: {ex.Message}");
            }

            ViewData["Categories"] = new SelectList(_context.Categories, "CategoryId", "Name", selectedCategories);
            return View(book);
        }

        // GET: Books/Delete/5 - Admin and Superadmin only
        [Authorize(Roles = "Admin,Superadmin")]
        public async Task<IActionResult> Delete(int id)
        {
            var book = await _bookService.GetBookByIdAsync(id);
            if (book == null)
            {
                return NotFound();
            }

            return View(book);
        }

        // POST: Books/Delete/5 - Admin and Superadmin only
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,Superadmin")]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            Console.WriteLine($"=== DELETE BOOK CONTROLLER ===");
            Console.WriteLine($"📅 Time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"👤 User: {User.Identity?.Name}");
            Console.WriteLine($"📚 Book ID: {id}");

            try
            {
                await _bookService.DeleteBookAsync(id);
                Console.WriteLine($"✅ Book {id} deleted successfully");
                TempData["SuccessMessage"] = "Book deleted successfully!";
                return RedirectToAction(nameof(Index));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error deleting book {id}: {ex.Message}");
                TempData["ErrorMessage"] = $"Error deleting book: {ex.Message}";
                return RedirectToAction(nameof(Index));
            }
        }

        // POST: Books/BorrowBook/5 - Available to all authenticated users
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BorrowBook(int bookId)
        {
            Console.WriteLine($"=== BORROW BOOK CONTROLLER ===");
            Console.WriteLine($"📅 Time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"👤 User: {User.Identity?.Name}");
            Console.WriteLine($"📚 Book ID: {bookId}");

            try
            {
                var userId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier).Value);
                Console.WriteLine($"👤 User ID: {userId}");

                // 🔒 FIX: Use race-condition safe method
                await _bookService.RequestBookBorrowSafeAsync(bookId, userId);
                Console.WriteLine($"✅ Borrow request submitted successfully");
                TempData["SuccessMessage"] = "Borrow request submitted successfully!";
            }
            catch (InvalidOperationException ex)
            {
                // Handle specific business logic errors
                Console.WriteLine($"❌ Business logic error: {ex.Message}");
                TempData["ErrorMessage"] = ex.Message;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                Console.WriteLine($"⚠️ Concurrency conflict during borrow: {ex.Message}");
                TempData["ErrorMessage"] = "Book availability changed while processing your request. Please try again.";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Unexpected error during borrow: {ex.Message}");
                TempData["ErrorMessage"] = $"Error requesting book: {ex.Message}";
            }

            return RedirectToAction(nameof(Details), new { id = bookId });
        }

        // POST: Books/ApproveRequest/5 - Admin and Superadmin only
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin,Superadmin")]
        public async Task<IActionResult> ApproveRequest(int transactionId)
        {
            Console.WriteLine($"=== APPROVE REQUEST CONTROLLER ===");
            Console.WriteLine($"📅 Time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"👤 Admin: {User.Identity?.Name}");
            Console.WriteLine($"🔄 Transaction ID: {transactionId}");

            try
            {
                var adminId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier).Value);
                Console.WriteLine($"👤 Admin ID: {adminId}");

                await _bookService.ApproveBookRequestAsync(transactionId, adminId);
                Console.WriteLine($"✅ Borrow request approved successfully");
                TempData["SuccessMessage"] = "Borrow request approved successfully!";
            }
            catch (DbUpdateConcurrencyException ex)
            {
                Console.WriteLine($"⚠️ Concurrency conflict during approval: {ex.Message}");
                TempData["ErrorMessage"] = "Transaction was modified by another admin. Please refresh and try again.";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error approving request: {ex.Message}");
                TempData["ErrorMessage"] = $"Error approving request: {ex.Message}";
            }

            return RedirectToAction("Index", "Borrow");
        }

        // 🧪 DEVELOPMENT ONLY: Test endpoint for race conditions
        [HttpGet]
        [Authorize(Roles = "Admin,Superadmin")]
        public IActionResult TestRaceCondition(int bookId)
        {
            ViewBag.BookId = bookId;
            return View();
        }

        // 🔍 GET: Books/BookAvailability/5 - AJAX endpoint to check availability
        [HttpGet]
        public async Task<IActionResult> BookAvailability(int bookId)
        {
            try
            {
                var book = await _bookService.GetBookByIdAsync(bookId);
                if (book == null)
                {
                    return Json(new { success = false, message = "Book not found" });
                }

                return Json(new
                {
                    success = true,
                    quantity = book.Quantity,
                    available = book.Quantity > 0,
                    title = book.Title
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error checking book availability: {ex.Message}");
                return Json(new { success = false, message = "Error checking availability" });
            }
        }

        // 🔍 GET: Books/UserBorrowStatus/5 - Check if user already borrowed this book
        [HttpGet]
        public async Task<IActionResult> UserBorrowStatus(int bookId)
        {
            try
            {
                var userId = int.Parse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier).Value);

                var existingBorrow = await _context.BorrowTransactions
                    .Where(bt => bt.BookId == bookId && bt.UserId == userId &&
                                (bt.Status == "Pending" || bt.Status == "Approved"))
                    .FirstOrDefaultAsync();

                return Json(new
                {
                    success = true,
                    hasBorrowed = existingBorrow != null,
                    status = existingBorrow?.Status
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error checking user borrow status: {ex.Message}");
                return Json(new { success = false, message = "Error checking status" });
            }
        }
    }
}