//using System;
//using System.Linq;
//using System.Threading.Tasks;
//using Microsoft.AspNetCore.Mvc;
//using Microsoft.EntityFrameworkCore;
//using BookLendingApp.Data;
//using BookLendingApp.Models;
//using Microsoft.AspNetCore.Authorization;
//using System.Security.Claims;

//namespace BookLendingApp.Controllers
//{
//    [Authorize(Roles = "Admin,Superadmin")]
//    public class AdminBorrowController : Controller
//    {
//        private readonly BookLendingDbContext _context;

//        public AdminBorrowController(BookLendingDbContext context)
//        {
//            _context = context;
//        }

//        // GET: AdminBorrow - Show pending requests
//        public async Task<IActionResult> Index()
//        {
//            var pendingTransactions = await _context.BorrowTransactions
//                .Include(b => b.Book)
//                .Include(b => b.User)
//                .Where(b => b.Status == "Pending")
//                .OrderByDescending(b => b.BorrowDate)
//                .ToListAsync();

//            return View(pendingTransactions);
//        }

//        // GET: AdminBorrow/History - Show all transactions
//        public async Task<IActionResult> History(string status = null, string userName = null, int page = 1)
//        {
//            ViewData["StatusFilter"] = status;
//            ViewData["UserNameFilter"] = userName;

//            var pageSize = 10; // Items per page

//            var query = _context.BorrowTransactions
//                .Include(b => b.Book)
//                .Include(b => b.User)
//                .Include(b => b.Admin)
//                .AsQueryable();

//            // Apply filters
//            if (!string.IsNullOrEmpty(status))
//            {
//                query = query.Where(b => b.Status == status);
//            }

//            if (!string.IsNullOrEmpty(userName))
//            {
//                query = query.Where(b => b.User.FullName.Contains(userName) || b.User.Username.Contains(userName));
//            }

//            var totalItems = await query.CountAsync();
//            var totalPages = (int)Math.Ceiling(totalItems / (double)pageSize);

//            // Adjust current page if out of range
//            page = Math.Max(1, Math.Min(page, Math.Max(1, totalPages)));

//            // Get the current page of transactions
//            var pagedTransactions = await query
//                .OrderByDescending(b => b.BorrowDate)
//                .Skip((page - 1) * pageSize)
//                .Take(pageSize)
//                .ToListAsync();

//            // Create ViewBag for pagination
//            ViewBag.CurrentPage = page;
//            ViewBag.TotalPages = totalPages;

//            return View(pagedTransactions);
//        }

//        // POST: AdminBorrow/Confirm
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Confirm(int id, string status)
//        {
//            if (id <= 0 || string.IsNullOrEmpty(status))
//            {
//                return BadRequest();
//            }

//            int adminId = GetCurrentUserId();

//            // Use stored procedure to confirm transaction
//            using (var command = _context.Database.GetDbConnection().CreateCommand())
//            {
//                command.CommandText = "sp_ConfirmTransaction";
//                command.CommandType = System.Data.CommandType.StoredProcedure;

//                var transactionIdParam = new Microsoft.Data.SqlClient.SqlParameter("@TransactionId", id);
//                var adminIdParam = new Microsoft.Data.SqlClient.SqlParameter("@AdminId", adminId);
//                var statusParam = new Microsoft.Data.SqlClient.SqlParameter("@Status", status);

//                command.Parameters.Add(transactionIdParam);
//                command.Parameters.Add(adminIdParam);
//                command.Parameters.Add(statusParam);

//                _context.Database.OpenConnection();
//                command.ExecuteNonQuery();
//            }

//            // If request was rejected, make the book available again
//            if (status == "Rejected")
//            {
//                var transaction = await _context.BorrowTransactions.FindAsync(id);
//                if (transaction != null)
//                {
//                    var book = await _context.Books.FindAsync(transaction.BookId);
//                    if (book != null)
//                    {
//                        book.Available = true;
//                        await _context.SaveChangesAsync();
//                    }
//                }
//            }

//            TempData["SuccessMessage"] = $"Request has been {status.ToLower()}.";
//            return RedirectToAction(nameof(Index));
//        }

//        // POST: AdminBorrow/Return
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Return(int id)
//        {
//            if (id <= 0)
//            {
//                return BadRequest();
//            }

//            int adminId = GetCurrentUserId();

//            // Use stored procedure to return book
//            using (var command = _context.Database.GetDbConnection().CreateCommand())
//            {
//                command.CommandText = "sp_ReturnBook";
//                command.CommandType = System.Data.CommandType.StoredProcedure;

//                var transactionIdParam = new Microsoft.Data.SqlClient.SqlParameter("@TransactionId", id);
//                var adminIdParam = new Microsoft.Data.SqlClient.SqlParameter("@AdminId", adminId);

//                command.Parameters.Add(transactionIdParam);
//                command.Parameters.Add(adminIdParam);

//                _context.Database.OpenConnection();
//                command.ExecuteNonQuery();
//            }

//            TempData["SuccessMessage"] = "Book has been returned.";
//            return RedirectToAction(nameof(History));
//        }

//        private int GetCurrentUserId()
//        {
//            var userIdClaim = User.FindFirst(ClaimTypes.NameIdentifier);

//            if (userIdClaim == null)
//                throw new ApplicationException("User ID not found in claims");

//            return int.Parse(userIdClaim.Value);
//        }
//    }
//}