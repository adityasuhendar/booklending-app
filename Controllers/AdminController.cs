 using BookLendingApp.Data;
using BookLendingApp.Models;
using BookLendingApp.Services;
using BookLendingApp.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using OfficeOpenXml.Style;

namespace BookLendingApp.Controllers
{
    [Authorize(Roles = "Admin,Superadmin")]
    public class AdminController : Controller
    {
        private readonly BookLendingDbContext _context;
        private readonly IReportService _reportService;
        private static readonly Dictionary<string, int?> _userCache = new();

        public AdminController(BookLendingDbContext context, IReportService reportService)
        {
            _context = context;
            _reportService = reportService;
        }

        // GET: Admin/Dashboard
        public async Task<IActionResult> Dashboard()
        {
            try
            {
                var stats = new AdminDashboardViewModel
                {
                    PendingRequestsCount = await _context.BorrowTransactions.CountAsync(bt => bt.Status == "Pending"),
                    ActiveLoansCount = await _context.BorrowTransactions.CountAsync(bt => bt.Status == "Borrowed"),
                    OverdueBooksCount = await _context.BorrowTransactions.CountAsync(bt => bt.Status == "Borrowed" && bt.DueDate < DateTime.UtcNow),
                    TotalBooksCount = await _context.Books.CountAsync(),
                    AvailableBooksCount = await _context.Books.CountAsync(b => b.Quantity > 0),
                    TotalUsersCount = await _context.Users.CountAsync(u => u.Role == "User")
                };

                return View(stats);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in Dashboard: {ex.Message}");
                return View(new AdminDashboardViewModel());
            }
        }

        // GET: Admin/BorrowRequests
        public async Task<IActionResult> BorrowRequests()
        {
            try
            {
                var pendingRequests = await _context.BorrowTransactions
                    .Include(bt => bt.Book!)
                    .ThenInclude(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                    .Include(bt => bt.User)
                    .Where(bt => bt.Status == "Pending")
                    .OrderBy(bt => bt.BorrowDate)
                    .ToListAsync();

                return View(pendingRequests);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in BorrowRequests: {ex.Message}");
                TempData["ErrorMessage"] = "Error loading pending requests.";
                return View(new List<BorrowTransaction>());
            }
        }

        // POST: Admin/ApproveRequest
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRequest(int transactionId, string? adminNotes)
        {
            var currentUserId = GetCurrentAdminUserId();
            if (currentUserId == null)
            {
                TempData["ErrorMessage"] = "Unable to identify current admin user.";
                return RedirectToAction("BorrowRequests");
            }

            try
            {
                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

                if (transaction == null || transaction.Status != "Pending")
                {
                    TempData["ErrorMessage"] = "Transaction not found or already processed.";
                    return RedirectToAction("BorrowRequests");
                }

                if (transaction.Book?.Quantity <= 0)
                {
                    TempData["ErrorMessage"] = "Book is no longer available.";
                    return RedirectToAction("BorrowRequests");
                }

                // Update transaction
                transaction.Status = "Borrowed";
                transaction.AdminId = currentUserId.Value;
                transaction.BorrowDate = DateTime.UtcNow;

                if (!string.IsNullOrEmpty(adminNotes))
                {
                    var currentNotes = transaction.Notes ?? "";
                    transaction.Notes = string.IsNullOrEmpty(currentNotes)
                        ? $"Admin Notes: {adminNotes}"
                        : $"{currentNotes} | Admin Notes: {adminNotes}";
                }

                if (transaction.Book != null)
                {
                    transaction.Book.Quantity--;
                }

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Request approved successfully. '{transaction.Book?.Title}' has been lent to {transaction.User?.Username}.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "Failed to approve request. Please try again.";
                Console.WriteLine($"Error approving request: {ex.Message}");
            }

            return RedirectToAction("BorrowRequests");
        }

        // POST: Admin/RejectRequest
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectRequest(int transactionId, string rejectionReason, string? customReason)
        {
            var currentUserId = GetCurrentAdminUserId();
            if (currentUserId == null)
            {
                TempData["ErrorMessage"] = "Unable to identify current admin user.";
                return RedirectToAction("BorrowRequests");
            }

            // ✅ FIX: Better logic for handling custom reason
            string finalReason;

            if (rejectionReason == "Other")
            {
                // If "Other" is selected, use custom reason
                if (string.IsNullOrWhiteSpace(customReason))
                {
                    TempData["ErrorMessage"] = "Custom reason is required when selecting 'Other'.";
                    return RedirectToAction("BorrowRequests");
                }
                finalReason = customReason.Trim();
            }
            else
            {
                // If predefined reason is selected, use it
                if (string.IsNullOrWhiteSpace(rejectionReason))
                {
                    TempData["ErrorMessage"] = "Rejection reason is required.";
                    return RedirectToAction("BorrowRequests");
                }
                finalReason = rejectionReason;
            }

            try
            {
                Console.WriteLine($"=== REJECT REQUEST ===");
                Console.WriteLine($"Admin: {User.Identity?.Name}");
                Console.WriteLine($"Transaction ID: {transactionId}");
                Console.WriteLine($"Rejection Reason: {rejectionReason}");
                Console.WriteLine($"Custom Reason: {customReason ?? "No custom reason"}");
                Console.WriteLine($"Final Reason: {finalReason}");

                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

                if (transaction == null || transaction.Status != "Pending")
                {
                    TempData["ErrorMessage"] = "Transaction not found or already processed.";
                    return RedirectToAction("BorrowRequests");
                }

                // ✅ FIX: Use proper status "Rejected" instead of "Cancelled"
                transaction.Status = "Rejected";
                transaction.AdminId = currentUserId.Value;

                // ✅ FIX: Use proper notes format with timestamp
                var currentTimeWIB = DateTime.UtcNow.AddHours(7);
                var rejectionDecision = $"\n\n[REJECTED by {User.Identity?.Name} at {currentTimeWIB:yyyy-MM-dd HH:mm} WIB]";
                rejectionDecision += $"\nReason: {finalReason}";

                transaction.Notes = (transaction.Notes ?? "") + rejectionDecision;

                await _context.SaveChangesAsync();

                Console.WriteLine($"✅ Request rejected successfully:");
                Console.WriteLine($"    Book: '{transaction.Book?.Title}'");
                Console.WriteLine($"    User: {transaction.User?.Username}");
                Console.WriteLine($"    Final rejection reason: {finalReason}");

                TempData["SuccessMessage"] = $"Request for '{transaction.Book?.Title}' has been rejected. Reason: {finalReason}";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "Failed to reject request. Please try again.";
                Console.WriteLine($"Error rejecting request: {ex.Message}");
            }

            return RedirectToAction("BorrowRequests");
        }

        // GET: Admin/AllTransactions
        public async Task<IActionResult> AllTransactions(string? status, string? search, int page = 1, int pageSize = 20)
        {
            try
            {
                // Validate pageSize
                if (pageSize != 10 && pageSize != 20 && pageSize != 50 && pageSize != 100)
                {
                    pageSize = 20; // Default
                }

                var query = _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .Include(bt => bt.Admin)
                    .AsQueryable();

                if (!string.IsNullOrEmpty(status) && status != "All")
                {
                    query = query.Where(bt => bt.Status == status);
                }

                if (!string.IsNullOrEmpty(search))
                {
                    var searchTerm = search.ToLower();
                    query = query.Where(bt =>
                        (bt.Book != null && (bt.Book.Title.ToLower().Contains(searchTerm) || bt.Book.Author.ToLower().Contains(searchTerm))) ||
                        (bt.User != null && bt.User.Username.ToLower().Contains(searchTerm)));
                }

                var totalItems = await query.CountAsync();
                var transactions = await query
                    .OrderByDescending(bt => bt.BorrowDate)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync();

                var viewModel = new AllTransactionsViewModel
                {
                    Transactions = transactions,
                    CurrentPage = page,
                    PageSize = pageSize, // Add this
                    TotalPages = (int)Math.Ceiling(totalItems / (double)pageSize),
                    TotalItems = totalItems, // Add this
                    CurrentStatus = status ?? "All",
                    SearchTerm = search ?? ""
                };

                return View(viewModel);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in AllTransactions: {ex.Message}");
                TempData["ErrorMessage"] = "Error loading transactions.";
                return View(new AllTransactionsViewModel());
            }
        }

        // GET: Admin/OverdueBooks
        public async Task<IActionResult> OverdueBooks()
        {
            try
            {
                var overdueTransactions = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .Where(bt => bt.Status == "Borrowed" && bt.DueDate < DateTime.UtcNow)
                    .OrderBy(bt => bt.DueDate)
                    .ToListAsync();

                return View(overdueTransactions);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in OverdueBooks: {ex.Message}");
                TempData["ErrorMessage"] = "Error loading overdue books.";
                return View(new List<BorrowTransaction>());
            }
        }

        // GET: Admin/UserManagement
        public async Task<IActionResult> UserManagement(string statusFilter = "All", string loanFilter = "All", string search = "", int page = 1, int pageSize = 20)
        {
            try
            {
                // Validate pageSize
                if (pageSize != 10 && pageSize != 20 && pageSize != 50 && pageSize != 100)
                {
                    pageSize = 20;
                }

                // Get all users with Role = "User"
                var query = _context.Users
                    .Where(u => u.Role.ToLower() == "user")
                    .AsQueryable();

                // Apply search filter
                if (!string.IsNullOrEmpty(search))
                {
                    var searchTerm = search.ToLower();
                    query = query.Where(u =>
                        u.Username.ToLower().Contains(searchTerm) ||
                        u.Email.ToLower().Contains(searchTerm) ||
                        u.FullName.ToLower().Contains(searchTerm));
                }

                var allUsers = await query.ToListAsync();
                var userIds = allUsers.Select(u => u.UserId).ToList();

                // Get borrow statistics
                var borrowStats = await _context.BorrowTransactions
                    .Where(bt => userIds.Contains(bt.UserId))
                    .GroupBy(bt => bt.UserId)
                    .Select(g => new
                    {
                        UserId = g.Key,
                        ActiveLoans = g.Count(bt => bt.Status == "Borrowed"),
                        OverdueLoans = g.Count(bt => bt.Status == "Borrowed" && bt.DueDate < DateTime.UtcNow),
                        TotalTransactions = g.Count()
                    })
                    .ToListAsync();

                // Create user models with stats
                var usersWithStats = allUsers.Select(u =>
                {
                    var stats = borrowStats.FirstOrDefault(bs => bs.UserId == u.UserId);
                    return new AdminUserManagementViewModel
                    {
                        UserId = u.UserId,
                        Username = u.Username ?? "",
                        Email = u.Email ?? "",
                        FullName = u.FullName ?? "",
                        IsActive = true, // Assuming all are active
                        ActiveLoansCount = stats?.ActiveLoans ?? 0,
                        OverdueLoansCount = stats?.OverdueLoans ?? 0,
                        CreatedDate = u.CreatedDate,
                        LastLoginDate = null,
                        Roles = new List<string> { "User" },
                        ActiveTransactions = stats?.ActiveLoans ?? 0,
                        TotalTransactions = stats?.TotalTransactions ?? 0,
                        IdentityUserId = null
                    };
                }).ToList();

                // Apply status filter
                if (statusFilter == "Active")
                {
                    usersWithStats = usersWithStats.Where(u => u.IsActive).ToList();
                }
                else if (statusFilter == "Inactive")
                {
                    usersWithStats = usersWithStats.Where(u => !u.IsActive).ToList();
                }

                // Apply loan filter
                if (loanFilter == "WithLoans")
                {
                    usersWithStats = usersWithStats.Where(u => u.ActiveLoansCount > 0).ToList();
                }
                else if (loanFilter == "NoLoans")
                {
                    usersWithStats = usersWithStats.Where(u => u.ActiveLoansCount == 0).ToList();
                }
                else if (loanFilter == "Overdue")
                {
                    usersWithStats = usersWithStats.Where(u => u.OverdueLoansCount > 0).ToList();
                }

                var totalItems = usersWithStats.Count;

                // Apply pagination
                var pagedUsers = usersWithStats
                    .OrderBy(u => u.Username)
                    .Skip((page - 1) * pageSize)
                    .Take(pageSize)
                    .ToList();

                // Create view model
                var viewModel = new UserManagementViewModel
                {
                    Users = pagedUsers,
                    CurrentPage = page,
                    PageSize = pageSize,
                    TotalPages = (int)Math.Ceiling(totalItems / (double)pageSize),
                    TotalItems = totalItems,
                    StatusFilter = statusFilter,
                    LoanFilter = loanFilter,
                    SearchTerm = search,

                    // Calculate statistics
                    TotalUsers = allUsers.Count,
                    ActiveUsers = usersWithStats.Count(u => u.IsActive),
                    TotalActiveLoans = usersWithStats.Sum(u => u.ActiveLoansCount),
                    TotalOverdueLoans = usersWithStats.Sum(u => u.OverdueLoansCount)
                };

                return View(viewModel);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"ERROR in UserManagement: {ex.Message}");
                TempData["ErrorMessage"] = $"Error loading user management data: {ex.Message}";
                return View(new UserManagementViewModel());
            }
        }

        // POST: Admin/DeleteUser
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int userId)
        {
            try
            {
                Console.WriteLine($"=== DELETE USER DEBUG ===");
                Console.WriteLine($"Attempting to delete UserId: {userId}");

                var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == userId);

                if (user == null)
                {
                    Console.WriteLine($"User not found: {userId}");
                    TempData["ErrorMessage"] = "User not found.";
                    return RedirectToAction("UserManagement");
                }

                Console.WriteLine($"Found user: {user.Username} (Role: {user.Role})");

                // Check if user has active loans
                var activeLoans = await _context.BorrowTransactions
                    .CountAsync(bt => bt.UserId == userId && bt.Status == "Borrowed");

                Console.WriteLine($"Active loans for user {userId}: {activeLoans}");

                if (activeLoans > 0)
                {
                    Console.WriteLine($"Cannot delete user {userId}: has {activeLoans} active loans");
                    TempData["ErrorMessage"] = $"Cannot delete user '{user.Username}'. User has {activeLoans} active loan(s). User must return all books first.";
                    return RedirectToAction("UserManagement");
                }

                // Check if user is admin/superadmin (case insensitive)
                var userRole = user.Role?.ToLower();
                if (userRole == "admin" || userRole == "superadmin")
                {
                    Console.WriteLine($"Cannot delete admin user: {userId} (Role: {user.Role})");
                    TempData["ErrorMessage"] = "Cannot delete admin or superadmin users.";
                    return RedirectToAction("UserManagement");
                }

                // Only allow deletion of regular users
                if (userRole != "user")
                {
                    Console.WriteLine($"Cannot delete user with role: {user.Role}");
                    TempData["ErrorMessage"] = $"Cannot delete user with role '{user.Role}'. Only regular users can be deleted.";
                    return RedirectToAction("UserManagement");
                }

                Console.WriteLine($"Deleting user: {user.Username} (ID: {userId}, Role: {user.Role})");

                // Delete user transactions first (if any historical data)
                var userTransactions = await _context.BorrowTransactions
                    .Where(bt => bt.UserId == userId)
                    .ToListAsync();

                if (userTransactions.Any())
                {
                    Console.WriteLine($"Found {userTransactions.Count} historical transactions for user");
                    _context.BorrowTransactions.RemoveRange(userTransactions);
                }

                // Delete user
                _context.Users.Remove(user);
                await _context.SaveChangesAsync();

                Console.WriteLine($"User deleted successfully: {userId}");
                TempData["SuccessMessage"] = $"User '{user.Username}' and all associated data have been permanently deleted.";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error deleting user {userId}: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = $"Failed to delete user. Error: {ex.Message}";
            }

            return RedirectToAction("UserManagement");
        }

        // POST: Admin/ForceReturnUserBooks
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ForceReturnUserBooks(int userId)
        {
            try
            {
                Console.WriteLine($"=== FORCE RETURN BOOKS DEBUG ===");
                Console.WriteLine($"Force returning books for UserId: {userId}");

                var user = await _context.Users.FirstOrDefaultAsync(u => u.UserId == userId);
                if (user == null)
                {
                    TempData["ErrorMessage"] = "User not found.";
                    return RedirectToAction("UserManagement");
                }

                Console.WriteLine($"Found user: {user.Username}");

                // Get all active loans for this user
                var activeTransactions = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Where(bt => bt.UserId == userId && bt.Status == "Borrowed")
                    .ToListAsync();

                Console.WriteLine($"Found {activeTransactions.Count} active loans for user {user.Username}");

                if (!activeTransactions.Any())
                {
                    TempData["InfoMessage"] = $"User '{user.Username}' has no active loans to return.";
                    return RedirectToAction("UserManagement");
                }

                var currentAdminId = GetCurrentAdminUserId();
                if (currentAdminId == null)
                {
                    TempData["ErrorMessage"] = "Unable to identify current admin user.";
                    return RedirectToAction("UserManagement");
                }

                Console.WriteLine($"Current admin ID: {currentAdminId}");

                // Return all books
                foreach (var transaction in activeTransactions)
                {
                    Console.WriteLine($"Processing transaction {transaction.TransactionId}");

                    transaction.Status = "Returned";
                    transaction.ReturnDate = DateTime.UtcNow;
                    transaction.AdminId = currentAdminId.Value;

                    var currentNotes = transaction.Notes ?? "";
                    var adminNote = $"Force returned by admin ({User.Identity?.Name}) on {DateTime.UtcNow:yyyy-MM-dd HH:mm} for user management";
                    transaction.Notes = string.IsNullOrEmpty(currentNotes)
                        ? adminNote
                        : $"{currentNotes} | {adminNote}";

                    // Increase book quantity
                    if (transaction.Book != null)
                    {
                        transaction.Book.Quantity++;
                        Console.WriteLine($"Returned book: {transaction.Book.Title} (Qty now: {transaction.Book.Quantity})");
                    }
                }

                await _context.SaveChangesAsync();

                Console.WriteLine($"Successfully returned {activeTransactions.Count} books for user {user.Username}");
                TempData["SuccessMessage"] = $"Successfully force-returned {activeTransactions.Count} book(s) for user '{user.Username}'. User can now be deleted if needed.";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error force returning books: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = $"Failed to return books. Error: {ex.Message}";
            }

            return RedirectToAction("UserManagement");
        }
        // GET: Admin/Reports
        [HttpGet]
        public async Task<IActionResult> Reports(
            DateTime? startDate,
            DateTime? endDate,
            string reportType = "All",
            string status = "All",
            string categoryFilter = "All",
            string searchTerm = "",
            int page = 1,
            int pageSize = 10)
        {
            try
            {
                // Set default dates if not provided
                if (!startDate.HasValue || !endDate.HasValue)
                {
                    var hasData = await _context.BorrowTransactions.AnyAsync();
                    if (hasData)
                    {
                        startDate = await _context.BorrowTransactions.MinAsync(bt => bt.BorrowDate);
                        endDate = await _context.BorrowTransactions.MaxAsync(bt => bt.BorrowDate);
                    }
                    else
                    {
                        startDate = DateTime.UtcNow.AddDays(-30);
                        endDate = DateTime.UtcNow;
                    }
                }

                var viewModel = new AdminReportViewModel
                {
                    StartDate = startDate.Value,
                    EndDate = endDate.Value,
                    ReportType = reportType,
                    Status = status,
                    CategoryFilter = categoryFilter,
                    SearchTerm = searchTerm,
                    Categories = await _context.Categories.OrderBy(c => c.Name).ToListAsync(),
                    CurrentPage = page,
                    PageSize = pageSize
                };

                await LoadReportData(viewModel);
                return View(viewModel);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GET Reports: {ex.Message}");
                return View(new AdminReportViewModel());
            }
        }

        // POST: Admin/Reports
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reports(AdminReportViewModel model)
        {
            try
            {
                model.Categories = await _context.Categories.OrderBy(c => c.Name).ToListAsync();
                await LoadReportData(model);
                return View(model);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in POST Reports: {ex.Message}");
                model.Categories = await _context.Categories.OrderBy(c => c.Name).ToListAsync();
                return View(model);
            }
        }
        // GET: Admin/ExportPDF
        public async Task<IActionResult> ExportPDF(DateTime startDate, DateTime endDate, string reportType = "All", string status = "All", string categoryFilter = "All", string searchTerm = "")
        {
            try
            {
                var viewModel = new AdminReportViewModel
                {
                    StartDate = startDate,
                    EndDate = endDate,
                    ReportType = reportType,
                    Status = status,
                    CategoryFilter = categoryFilter,
                    SearchTerm = searchTerm,
                    Categories = await _context.Categories.ToListAsync()
                };

                await LoadReportData(viewModel);
                var pdfBytes = await _reportService.GeneratePDFReport(viewModel);
                var fileName = $"Library_Report_{startDate:yyyyMMdd}_{endDate:yyyyMMdd}.pdf";

                return File(pdfBytes, "application/pdf", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating PDF: {ex.Message}");
                TempData["ErrorMessage"] = "Failed to generate PDF report.";
                return RedirectToAction("Reports");
            }
        }

        // GET: Admin/ExportExcel
        public async Task<IActionResult> ExportExcel(DateTime startDate, DateTime endDate, string reportType = "All", string status = "All", string categoryFilter = "All", string searchTerm = "")
        {
            try
            {
                var viewModel = new AdminReportViewModel
                {
                    StartDate = startDate,
                    EndDate = endDate,
                    ReportType = reportType,
                    Status = status,
                    CategoryFilter = categoryFilter,
                    SearchTerm = searchTerm,
                    Categories = await _context.Categories.ToListAsync()
                };

                await LoadReportData(viewModel);
                var excelBytes = await _reportService.GenerateExcelReport(viewModel);
                var fileName = $"Library_Report_{startDate:yyyyMMdd}_{endDate:yyyyMMdd}.xlsx";

                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating Excel: {ex.Message}");
                TempData["ErrorMessage"] = "Failed to generate Excel report.";
                return RedirectToAction("Reports");
            }
        }

        // POST: Admin/MarkAsReturned
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MarkAsReturned(int transactionId, string? returnNotes)
        {
            var currentUserId = GetCurrentAdminUserId();
            if (currentUserId == null)
            {
                TempData["ErrorMessage"] = "Unable to identify current admin user.";
                return RedirectToAction("AllTransactions");
            }

            try
            {
                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

                if (transaction == null || transaction.Status != "Borrowed")
                {
                    TempData["ErrorMessage"] = "Transaction not found or not currently borrowed.";
                    return RedirectToAction("AllTransactions");
                }

                // Update transaction
                transaction.Status = "Returned";
                transaction.ReturnDate = DateTime.UtcNow;
                transaction.AdminId = currentUserId.Value;

                if (!string.IsNullOrEmpty(returnNotes))
                {
                    var currentNotes = transaction.Notes ?? "";
                    transaction.Notes = string.IsNullOrEmpty(currentNotes)
                        ? $"Return Notes: {returnNotes}"
                        : $"{currentNotes} | Return Notes: {returnNotes}";
                }

                // Increase book quantity
                if (transaction.Book != null)
                {
                    transaction.Book.Quantity++;
                }

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Book '{transaction.Book?.Title}' has been returned by {transaction.User?.Username}.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "Failed to mark as returned. Please try again.";
                Console.WriteLine($"Error marking as returned: {ex.Message}");
            }

            return RedirectToAction("AllTransactions");
        }
        // GET: Admin/CategoryManagement
        public async Task<IActionResult> CategoryManagement()
        {
            try
            {
                Console.WriteLine($"=== CATEGORY MANAGEMENT DEBUG ===");
                Console.WriteLine($"Current admin: {User.Identity?.Name}");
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
                    Console.WriteLine($"  - {cat.Name}: {bookCount} book assignments");
                }

                return View(categories);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading categories: {ex.Message}");
                TempData["ErrorMessage"] = "Failed to load categories.";
                return View(new List<Category>());
            }
        }

        // GET: Admin/CreateCategory
        public IActionResult CreateCategory()
        {
            return View(new Category());
        }

        // POST: Admin/CreateCategory
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateCategory(Category category)
        {
            try
            {
                Console.WriteLine($"=== CREATE CATEGORY DEBUG ===");
                Console.WriteLine($"User: {User.Identity?.Name}");
                Console.WriteLine($"Attempting to create category: '{category.Name}'");
                Console.WriteLine($"Description: '{category.Description}'");

                if (ModelState.IsValid)
                {
                    // Check if category name already exists (case insensitive)
                    var existingCategory = await _context.Categories
                        .FirstOrDefaultAsync(c => c.Name.ToLower() == category.Name.Trim().ToLower());

                    if (existingCategory != null)
                    {
                        Console.WriteLine($"Category already exists: {category.Name}");
                        ModelState.AddModelError("Name", "A category with this name already exists.");
                        return View(category);
                    }

                    // Clean up input
                    category.Name = category.Name.Trim();
                    category.Description = string.IsNullOrWhiteSpace(category.Description) ? null : category.Description.Trim();

                    _context.Categories.Add(category);
                    await _context.SaveChangesAsync();

                    Console.WriteLine($"Category created successfully: {category.Name} (ID: {category.CategoryId})");
                    TempData["SuccessMessage"] = $"Category '{category.Name}' created successfully!";

                    return RedirectToAction("CategoryManagement");
                }

                Console.WriteLine("Model validation failed");
                foreach (var error in ModelState.Values.SelectMany(v => v.Errors))
                {
                    Console.WriteLine($"  Validation error: {error.ErrorMessage}");
                }

                return View(category);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error creating category: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = "Failed to create category. Please try again.";
                return View(category);
            }
        }

        // GET: Admin/EditCategory/5
        public async Task<IActionResult> EditCategory(int id)
        {
            try
            {
                Console.WriteLine($"=== EDIT CATEGORY DEBUG ===");
                Console.WriteLine($"Loading category ID: {id}");

                var category = await _context.Categories
                    .FirstOrDefaultAsync(c => c.CategoryId == id);

                if (category == null)
                {
                    Console.WriteLine($"Category not found: {id}");
                    TempData["ErrorMessage"] = "Category not found.";
                    return RedirectToAction("CategoryManagement");
                }

                Console.WriteLine($"Editing category: {category.Name} (ID: {id})");
                return View(category);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading category for edit: {ex.Message}");
                TempData["ErrorMessage"] = "Failed to load category.";
                return RedirectToAction("CategoryManagement");
            }
        }

        // POST: Admin/EditCategory/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> EditCategory(int id, Category category)
        {
            try
            {
                if (id != category.CategoryId)
                {
                    Console.WriteLine($"ID mismatch: URL ID {id} vs Model ID {category.CategoryId}");
                    TempData["ErrorMessage"] = "Invalid category data.";
                    return RedirectToAction("CategoryManagement");
                }

                Console.WriteLine($"=== UPDATE CATEGORY DEBUG ===");
                Console.WriteLine($"User: {User.Identity?.Name}");
                Console.WriteLine($"Updating category ID {id}: '{category.Name}'");
                Console.WriteLine($"New description: '{category.Description}'");

                if (ModelState.IsValid)
                {
                    // Check if another category with same name exists
                    var existingCategory = await _context.Categories
                        .FirstOrDefaultAsync(c => c.Name.ToLower() == category.Name.Trim().ToLower() && c.CategoryId != id);

                    if (existingCategory != null)
                    {
                        Console.WriteLine($"Another category with name '{category.Name}' already exists (ID: {existingCategory.CategoryId})");
                        ModelState.AddModelError("Name", "Another category with this name already exists.");
                        return View(category);
                    }

                    var existingEntity = await _context.Categories.FirstOrDefaultAsync(c => c.CategoryId == id);
                    if (existingEntity == null)
                    {
                        Console.WriteLine($"Category entity not found for update: {id}");
                        TempData["ErrorMessage"] = "Category not found.";
                        return RedirectToAction("CategoryManagement");
                    }

                    // Update fields
                    existingEntity.Name = category.Name.Trim();
                    existingEntity.Description = string.IsNullOrWhiteSpace(category.Description) ? null : category.Description.Trim();

                    await _context.SaveChangesAsync();

                    Console.WriteLine($"Category updated successfully: {existingEntity.Name}");
                    TempData["SuccessMessage"] = $"Category '{existingEntity.Name}' updated successfully!";

                    return RedirectToAction("CategoryManagement");
                }

                Console.WriteLine("Model validation failed during edit");
                foreach (var error in ModelState.Values.SelectMany(v => v.Errors))
                {
                    Console.WriteLine($"  Validation error: {error.ErrorMessage}");
                }

                return View(category);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error updating category: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = "Failed to update category.";
                return View(category);
            }
        }

        // POST: Admin/DeleteCategory/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteCategory(int id)
        {
            try
            {
                Console.WriteLine($"=== DELETE CATEGORY DEBUG ===");
                Console.WriteLine($"User: {User.Identity?.Name}");
                Console.WriteLine($"Attempting to delete category ID: {id}");

                var category = await _context.Categories
                    .Include(c => c.BookCategories)
                    .FirstOrDefaultAsync(c => c.CategoryId == id);

                if (category == null)
                {
                    Console.WriteLine($"Category not found: {id}");
                    TempData["ErrorMessage"] = "Category not found.";
                    return RedirectToAction("CategoryManagement");
                }

                var bookCount = category.BookCategories?.Count ?? 0;
                Console.WriteLine($"Found category: {category.Name} with {bookCount} book assignments");

                if (bookCount > 0)
                {
                    Console.WriteLine($"Cannot delete category with book assignments: {bookCount} books assigned");
                    TempData["ErrorMessage"] = $"Cannot delete category '{category.Name}' because it has {bookCount} book(s) assigned to it. Please remove all book assignments first.";
                    return RedirectToAction("CategoryManagement");
                }

                _context.Categories.Remove(category);
                await _context.SaveChangesAsync();

                Console.WriteLine($"Category deleted successfully: {category.Name}");
                TempData["SuccessMessage"] = $"Category '{category.Name}' deleted successfully!";
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error deleting category: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = "Failed to delete category.";
            }

            return RedirectToAction("CategoryManagement");
        }
        // GET: Admin/CategoryBooks/5
        // Show all books in a specific category
        public async Task<IActionResult> CategoryBooks(int id)
        {
            try
            {
                Console.WriteLine($"=== CATEGORY BOOKS DEBUG ===");
                Console.WriteLine($"Current admin: {User.Identity?.Name}");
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
                    return RedirectToAction("CategoryManagement");
                }

                var books = category.BookCategories?.Select(bc => bc.Book).ToList() ?? new List<Book>();
                Console.WriteLine($"Found {books.Count} books in category '{category.Name}'");

                foreach (var book in books)
                {
                    Console.WriteLine($"  - {book.Title} (Qty: {book.Quantity}, Available: {book.Quantity > 0})");
                }

                // Create view model for better data handling
                var viewModel = new CategoryBooksViewModel
                {
                    Category = category,
                    Books = books,
                    TotalBooks = books.Count,
                    AvailableBooks = books.Count(b => b.Quantity > 0),
                    BorrowedBooks = books.Count(b => b.Quantity == 0)
                };

                ViewBag.CategoryName = category.Name;
                ViewBag.CategoryDescription = category.Description;
                ViewBag.CategoryId = category.CategoryId;
                ViewBag.IsAdmin = User.IsInRole("Admin") || User.IsInRole("Superadmin");

                return View(viewModel);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error loading category books: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = "Failed to load books for this category.";
                return RedirectToAction("CategoryManagement");
            }
        }
        // POST: Admin/SendOverdueReminder
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SendOverdueReminder(int transactionId)
        {
            try
            {
                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

                if (transaction == null || transaction.Status != "Borrowed")
                {
                    TempData["ErrorMessage"] = "Transaction not found or not currently borrowed.";
                    return RedirectToAction("OverdueBooks");
                }

                // Add reminder note
                var reminderNote = $"Reminder sent on {DateTime.UtcNow:dd/MM/yyyy HH:mm} by {User.Identity?.Name}";
                var currentNotes = transaction.Notes ?? "";
                transaction.Notes = string.IsNullOrEmpty(currentNotes)
                    ? reminderNote
                    : $"{currentNotes} | {reminderNote}";

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Reminder sent to {transaction.User?.Username} for book '{transaction.Book?.Title}'.";
            }
            catch (Exception ex)
            {
                TempData["ErrorMessage"] = "Failed to send reminder. Please try again.";
                Console.WriteLine($"Error sending reminder: {ex.Message}");
            }

            return RedirectToAction("OverdueBooks");
        }

        // PRIVATE HELPER METHODS

        // Load Report Data with comprehensive filtering
        private async Task LoadReportData(AdminReportViewModel model)
        {
            try
            {
                var startDate = model.StartDate.Date;
                var endDate = model.EndDate.Date.AddDays(1);

                var query = _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .ThenInclude(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                    .Include(bt => bt.User)
                    .Include(bt => bt.Admin)
                    .Where(bt => bt.BorrowDate >= startDate && bt.BorrowDate < endDate);

                // Apply filters
                if (!string.IsNullOrEmpty(model.Status) && model.Status != "All")
                    query = query.Where(bt => bt.Status == model.Status);

                if (!string.IsNullOrEmpty(model.CategoryFilter) && model.CategoryFilter != "All" && int.TryParse(model.CategoryFilter, out int categoryId))
                    query = query.Where(bt => bt.Book.BookCategories.Any(bc => bc.CategoryId == categoryId));

                if (!string.IsNullOrEmpty(model.SearchTerm))
                {
                    var searchTerm = model.SearchTerm.ToLower();
                    query = query.Where(bt =>
                        (bt.Book != null && (bt.Book.Title.ToLower().Contains(searchTerm) ||
                                            bt.Book.Author.ToLower().Contains(searchTerm))) ||
                        (bt.User != null && bt.User.Username.ToLower().Contains(searchTerm)));
                }

                // Get total count before pagination
                model.TotalItems = await query.CountAsync();

                // Apply pagination
                model.Transactions = await query
                    .OrderBy(bt => bt.BorrowDate)
                    .Skip((model.CurrentPage - 1) * model.PageSize)
                    .Take(model.PageSize)
                    .ToListAsync();

                // Calculate statistics
                model.TotalTransactions = model.TotalItems;
                model.PendingCount = await query.CountAsync(t => t.Status == "Pending");
                model.BorrowedCount = await query.CountAsync(t => t.Status == "Borrowed");
                model.ReturnedCount = await query.CountAsync(t => t.Status == "Returned");
                model.CancelledCount = await query.CountAsync(t => t.Status == "Cancelled");
                model.OverdueCount = await query.CountAsync(t => t.Status == "Borrowed" && t.DueDate < DateTime.UtcNow);

                model.DailyTrendData = await GetDailyTrendData(startDate, endDate);

                if (model.ReportType == "All" || model.ReportType == "Books")
                    model.BookStatistics = await GetBookStatistics(startDate, endDate);

                if (model.ReportType == "All" || model.ReportType == "Users")
                    model.UserStatistics = await GetUserStatistics(startDate, endDate);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in LoadReportData: {ex.Message}");
                // Set default values on error
                model.TotalTransactions = 0;
                model.Transactions = new List<BorrowTransaction>();
            }
        }

        // Get Book Statistics
        private async Task<List<ReportBookStatistic>> GetBookStatistics(DateTime startDate, DateTime endDate)
        {
            try
            {
                // Get all transactions in date range first
                var transactionsInRange = await _context.BorrowTransactions
                    .Where(bt => bt.BorrowDate >= startDate && bt.BorrowDate < endDate)
                    .Select(bt => new { bt.BookId, bt.Status })
                    .ToListAsync();

                var currentBorrowedBooks = await _context.BorrowTransactions
                    .Where(bt => bt.Status == "Borrowed")
                    .GroupBy(bt => bt.BookId)
                    .Select(g => new { BookId = g.Key, Count = g.Count() })
                    .ToListAsync();

                // Group transactions by BookId
                var bookStats = transactionsInRange
                    .GroupBy(t => t.BookId)
                    .Select(g => new
                    {
                        BookId = g.Key,
                        TotalBorrows = g.Count(),
                        TotalReturned = g.Count(t => t.Status == "Returned")
                    })
                    .Where(bs => bs.TotalBorrows > 0)
                    .ToList();

                if (!bookStats.Any()) return new List<ReportBookStatistic>();

                var bookIds = bookStats.Select(bs => bs.BookId).ToList();

                // Get books with statistics
                var books = await _context.Books
                    .Include(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                    .Where(b => bookIds.Contains(b.BookId))
                    .ToListAsync();

                return books.Select(b =>
                {
                    var stats = bookStats.First(bs => bs.BookId == b.BookId);
                    var currentBorrowed = currentBorrowedBooks.FirstOrDefault(cb => cb.BookId == b.BookId);

                    return new ReportBookStatistic
                    {
                        BookId = b.BookId,
                        Title = b.Title,
                        Author = b.Author,
                        TotalBorrows = stats.TotalBorrows,
                        CurrentlyBorrowed = currentBorrowed?.Count ?? 0,
                        TotalReturned = stats.TotalReturned,
                        Categories = string.Join(", ", b.BookCategories.Select(bc => bc.Category!.Name))
                    };
                })
                .OrderByDescending(bs => bs.TotalBorrows)
                .ToList();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GetBookStatistics: {ex.Message}");
                return new List<ReportBookStatistic>();
            }
        }

        // Get User Statistics
        private async Task<List<ReportUserStatistic>> GetUserStatistics(DateTime startDate, DateTime endDate)
        {
            try
            {
                // Get all transactions in date range first
                var transactionsInRange = await _context.BorrowTransactions
                    .Where(bt => bt.BorrowDate >= startDate && bt.BorrowDate < endDate)
                    .Select(bt => new { bt.UserId, bt.BorrowDate })
                    .ToListAsync();

                var currentBorrowedUsers = await _context.BorrowTransactions
                    .Where(bt => bt.Status == "Borrowed")
                    .Select(bt => new { bt.UserId, IsOverdue = bt.DueDate < DateTime.UtcNow })
                    .ToListAsync();

                // Group transactions by UserId
                var userStats = transactionsInRange
                    .GroupBy(t => t.UserId)
                    .Select(g => new
                    {
                        UserId = g.Key,
                        TotalBorrows = g.Count(),
                        LastActivity = g.Max(t => t.BorrowDate)
                    })
                    .Where(us => us.TotalBorrows > 0)
                    .ToList();

                var currentBorrowedStats = currentBorrowedUsers
                    .GroupBy(t => t.UserId)
                    .Select(g => new
                    {
                        UserId = g.Key,
                        CurrentlyBorrowed = g.Count(),
                        OverdueBooks = g.Count(t => t.IsOverdue)
                    })
                    .ToList();

                if (!userStats.Any()) return new List<ReportUserStatistic>();

                var userIds = userStats.Select(us => us.UserId).ToList();

                // Get users with statistics
                var users = await _context.Users
                    .Where(u => u.Role == "User" && userIds.Contains(u.UserId))
                    .ToListAsync();

                return users.Select(u =>
                {
                    var stats = userStats.First(us => us.UserId == u.UserId);
                    var currentStats = currentBorrowedStats.FirstOrDefault(cs => cs.UserId == u.UserId);

                    return new ReportUserStatistic
                    {
                        UserId = u.UserId,
                        Username = u.Username,
                        Email = u.Email,
                        TotalBorrows = stats.TotalBorrows,
                        CurrentlyBorrowed = currentStats?.CurrentlyBorrowed ?? 0,
                        OverdueBooks = currentStats?.OverdueBooks ?? 0,
                        LastActivity = stats.LastActivity
                    };
                })
                .OrderByDescending(us => us.TotalBorrows)
                .ToList();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GetUserStatistics: {ex.Message}");
                return new List<ReportUserStatistic>();
            }
        }

        // Get Daily Trend Data
        private async Task<List<DailyTransactionData>> GetDailyTrendData(DateTime startDate, DateTime endDate)
        {
            try
            {
                var dailyData = await _context.BorrowTransactions
                    .Where(bt => bt.BorrowDate >= startDate && bt.BorrowDate < endDate)
                    .GroupBy(bt => bt.BorrowDate.Date)
                    .Select(g => new DailyTransactionData
                    {
                        Date = g.Key,
                        TransactionCount = g.Count(),
                        DateLabel = g.Key.ToString("MMM dd")
                    })
                    .OrderBy(d => d.Date)
                    .ToListAsync();

                // Fill in missing dates with 0 transactions
                var result = new List<DailyTransactionData>();
                var currentDate = startDate.Date;

                while (currentDate < endDate.Date)
                {
                    var existing = dailyData.FirstOrDefault(d => d.Date == currentDate);
                    if (existing != null)
                    {
                        result.Add(existing);
                    }
                    else
                    {
                        result.Add(new DailyTransactionData
                        {
                            Date = currentDate,
                            TransactionCount = 0,
                            DateLabel = currentDate.ToString("MMM dd")
                        });
                    }
                    currentDate = currentDate.AddDays(1);
                }

                return result;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error in GetDailyTrendData: {ex.Message}");
                return new List<DailyTransactionData>();
            }
        }

        // Get Current Admin User ID with caching
        private int? GetCurrentAdminUserId()
        {
            if (User?.Identity?.Name == null) return null;

            var username = User.Identity.Name;

            // Check cache first
            if (_userCache.TryGetValue(username, out var cachedUserId))
            {
                return cachedUserId;
            }

            // Query database and cache result
            var user = _context.Users.FirstOrDefault(u => u.Username == username);
            var userId = user?.UserId;

            // Cache the result
            _userCache[username] = userId;

            // Simple cache cleanup (remove old entries periodically)
            if (_userCache.Count > 100)
            {
                _userCache.Clear();
            }

            return userId;
        }

        // Di AdminController.cs

        // Method untuk Export Excel All Transactions
        [HttpGet]
        public async Task<IActionResult> ExportAllTransactionsExcel(string status = "All", string search = "")
        {
            try
            {
                // Get filtered transactions
                var query = _context.BorrowTransactions
                    .Include(t => t.Book)
                    .Include(t => t.User)
                    .AsQueryable();

                // Apply filters
                if (status != "All")
                {
                    query = query.Where(t => t.Status == status);
                }

                if (!string.IsNullOrEmpty(search))
                {
                    query = query.Where(t =>
                        t.Book.Title.Contains(search) ||
                        t.Book.Author.Contains(search) ||
                        t.User.Username.Contains(search));
                }

                var transactions = await query
                    .OrderByDescending(t => t.BorrowDate)
                    .ToListAsync();

                // Gunakan service
                var excelBytes = await _reportService.GenerateTransactionsExcel(transactions, status, search);
                var fileName = $"AllTransactions_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";

                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating Excel: {ex.Message}");
                TempData["ErrorMessage"] = "Failed to export transactions to Excel.";
                return RedirectToAction("AllTransactions");
            }
        }

        // Method untuk Export PDF All Transactions
        [HttpGet]
        public async Task<IActionResult> ExportAllTransactionsPDF(string status = "All", string search = "")
        {
            try
            {
                // Get filtered transactions
                var query = _context.BorrowTransactions
                    .Include(t => t.Book)
                    .Include(t => t.User)
                    .AsQueryable();

                // Apply filters
                if (status != "All")
                {
                    query = query.Where(t => t.Status == status);
                }

                if (!string.IsNullOrEmpty(search))
                {
                    query = query.Where(t =>
                        t.Book.Title.Contains(search) ||
                        t.Book.Author.Contains(search) ||
                        t.User.Username.Contains(search));
                }

                var transactions = await query
                    .OrderByDescending(t => t.BorrowDate)
                    .ToListAsync();

                // Gunakan service
                var pdfBytes = await _reportService.GenerateTransactionsPDF(transactions, status, search);
                var fileName = $"AllTransactions_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";

                return File(pdfBytes, "application/pdf", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating PDF: {ex.Message}");
                TempData["ErrorMessage"] = "Failed to export transactions to PDF.";
                return RedirectToAction("AllTransactions");
            }
        }
        // Method untuk Export Excel Users
        [HttpGet]
        public async Task<IActionResult> ExportUsersExcel(string statusFilter = "All", string loanFilter = "All", string search = "")
        {
            try
            {
                // Get filtered users (same logic as UserManagement)
                var query = _context.Users
                    .Where(u => u.Role.ToLower() == "user")
                    .AsQueryable();

                if (!string.IsNullOrEmpty(search))
                {
                    var searchTerm = search.ToLower();
                    query = query.Where(u =>
                        u.Username.ToLower().Contains(searchTerm) ||
                        u.Email.ToLower().Contains(searchTerm) ||
                        u.FullName.ToLower().Contains(searchTerm));
                }

                var users = await query.OrderBy(u => u.Username).ToListAsync();
                var userIds = users.Select(u => u.UserId).ToList();

                // Get borrow statistics
                var borrowStats = await _context.BorrowTransactions
                    .Where(bt => userIds.Contains(bt.UserId))
                    .GroupBy(bt => bt.UserId)
                    .Select(g => new
                    {
                        UserId = g.Key,
                        ActiveLoans = g.Count(bt => bt.Status == "Borrowed"),
                        OverdueLoans = g.Count(bt => bt.Status == "Borrowed" && bt.DueDate < DateTime.UtcNow),
                        TotalTransactions = g.Count(),
                        LastActivity = g.Max(bt => bt.BorrowDate)
                    })
                    .ToListAsync();

                // Create view models
                var userViewModels = users.Select(u =>
                {
                    var stats = borrowStats.FirstOrDefault(bs => bs.UserId == u.UserId);
                    return new ReportUserStatistic
                    {
                        UserId = u.UserId,
                        Username = u.Username,
                        Email = u.Email,
                        TotalBorrows = stats?.TotalTransactions ?? 0,
                        CurrentlyBorrowed = stats?.ActiveLoans ?? 0,
                        OverdueBooks = stats?.OverdueLoans ?? 0,
                        LastActivity = stats?.LastActivity ?? u.CreatedDate
                    };
                }).ToList();

                // Apply filters
                if (loanFilter == "WithLoans")
                {
                    userViewModels = userViewModels.Where(u => u.CurrentlyBorrowed > 0).ToList();
                }
                else if (loanFilter == "NoLoans")
                {
                    userViewModels = userViewModels.Where(u => u.CurrentlyBorrowed == 0).ToList();
                }
                else if (loanFilter == "Overdue")
                {
                    userViewModels = userViewModels.Where(u => u.OverdueBooks > 0).ToList();
                }

                // Use service
                var excelBytes = await _reportService.GenerateUsersExcel(userViewModels, statusFilter, loanFilter, search);
                var fileName = $"UserManagement_{DateTime.Now:yyyyMMdd_HHmmss}.xlsx";

                return File(excelBytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating Excel: {ex.Message}");
                TempData["ErrorMessage"] = "Failed to export users to Excel.";
                return RedirectToAction("UserManagement");
            }
        }

        // Method untuk Export PDF Users  
        [HttpGet]
        public async Task<IActionResult> ExportUsersPDF(string statusFilter = "All", string loanFilter = "All", string search = "")
        {
            try
            {
                // Get filtered users (same logic as UserManagement)
                var query = _context.Users
                    .Where(u => u.Role.ToLower() == "user")
                    .AsQueryable();

                if (!string.IsNullOrEmpty(search))
                {
                    var searchTerm = search.ToLower();
                    query = query.Where(u =>
                        u.Username.ToLower().Contains(searchTerm) ||
                        u.Email.ToLower().Contains(searchTerm) ||
                        u.FullName.ToLower().Contains(searchTerm));
                }

                var users = await query.OrderBy(u => u.Username).ToListAsync();
                var userIds = users.Select(u => u.UserId).ToList();

                // Get borrow statistics
                var borrowStats = await _context.BorrowTransactions
                    .Where(bt => userIds.Contains(bt.UserId))
                    .GroupBy(bt => bt.UserId)
                    .Select(g => new
                    {
                        UserId = g.Key,
                        ActiveLoans = g.Count(bt => bt.Status == "Borrowed"),
                        OverdueLoans = g.Count(bt => bt.Status == "Borrowed" && bt.DueDate < DateTime.UtcNow),
                        TotalTransactions = g.Count(),
                        LastActivity = g.Max(bt => bt.BorrowDate)
                    })
                    .ToListAsync();

                // Create view models
                var userViewModels = users.Select(u =>
                {
                    var stats = borrowStats.FirstOrDefault(bs => bs.UserId == u.UserId);
                    return new ReportUserStatistic
                    {
                        UserId = u.UserId,
                        Username = u.Username,
                        Email = u.Email,
                        TotalBorrows = stats?.TotalTransactions ?? 0,
                        CurrentlyBorrowed = stats?.ActiveLoans ?? 0,
                        OverdueBooks = stats?.OverdueLoans ?? 0,
                        LastActivity = stats?.LastActivity ?? u.CreatedDate
                    };
                }).ToList();

                // Apply filters
                if (loanFilter == "WithLoans")
                {
                    userViewModels = userViewModels.Where(u => u.CurrentlyBorrowed > 0).ToList();
                }
                else if (loanFilter == "NoLoans")
                {
                    userViewModels = userViewModels.Where(u => u.CurrentlyBorrowed == 0).ToList();
                }
                else if (loanFilter == "Overdue")
                {
                    userViewModels = userViewModels.Where(u => u.OverdueBooks > 0).ToList();
                }
                // Use service
                var pdfBytes = await _reportService.GenerateUsersPDF(userViewModels, statusFilter, loanFilter, search);
                var fileName = $"UserManagement_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";

                return File(pdfBytes, "application/pdf", fileName);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error generating PDF: {ex.Message}");
                TempData["ErrorMessage"] = "Failed to export users to PDF.";
                return RedirectToAction("UserManagement");
            }
        }
    }
}