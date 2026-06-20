using BookLendingApp.Data;
using BookLendingApp.Models;
using BookLendingApp.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookLendingApp.Controllers
{
    [Authorize]
    public class BorrowController : Controller
    {
        private readonly BookLendingDbContext _context;
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<BorrowController> _logger;

        // 🕐 WIB TimeZone Support
        private static readonly TimeZoneInfo WIBTimeZone = TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");

        public BorrowController(
            BookLendingDbContext context,
            IServiceProvider serviceProvider,
            ILogger<BorrowController> logger)
        {
            _context = context;
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        /// <summary>
        /// Helper method to get current WIB time
        /// </summary>
        private DateTime GetCurrentWIBTime()
        {
            return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, WIBTimeZone);
        }

        /// <summary>
        /// Helper method to convert UTC to WIB for display
        /// </summary>
        private DateTime ConvertUTCToWIB(DateTime utcTime)
        {
            try
            {
                var wibTimeZone = TimeZoneInfo.FindSystemTimeZoneById("SE Asia Standard Time");
                if (utcTime.Kind != DateTimeKind.Utc)
                {
                    utcTime = DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);
                }
                return TimeZoneInfo.ConvertTimeFromUtc(utcTime, wibTimeZone);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Timezone conversion error: {ex.Message}");
                return utcTime.AddHours(7); // Fallback: add 7 hours for WIB
            }
        }

        // GET: Borrow/Index (My Loans) - Keep existing implementation
        public async Task<IActionResult> Index()
        {
            var currentTimeWIB = GetCurrentWIBTime();
            var currentTimeUTC = DateTime.UtcNow;

            Console.WriteLine($"=== MY LOANS REQUEST ===");
            Console.WriteLine($"User: {User.Identity?.Name}");
            Console.WriteLine($"Time UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"Time WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");

            var currentUserId = GetCurrentUserId();
            if (currentUserId == null)
            {
                Console.WriteLine($"❌ User not authenticated");
                return RedirectToAction("Login", "Account");
            }

            try
            {
                var loans = await _context.BorrowTransactions
                    .Include(bt => bt.Book!)
                    .ThenInclude(b => b.BookCategories)
                    .ThenInclude(bc => bc.Category)
                    .Include(bt => bt.User)
                    .Include(bt => bt.Admin)
                    .Where(bt => bt.UserId == currentUserId.Value)
                    .OrderByDescending(bt => bt.BorrowDate)
                    .ToListAsync();

                Console.WriteLine($"✅ Found {loans.Count} loan records for user {currentUserId.Value}");
                return View(loans);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error in BorrowController.Index: {ex.Message}");
                return View(new List<BorrowTransaction>());
            }
        }

        // 🔒 NEW: Check book availability with real-time data
        [HttpGet]
        public async Task<IActionResult> CheckAvailability(int bookId)
        {
            try
            {
                _logger.LogInformation("📊 Checking availability for book {BookId}", bookId);

                var book = await _context.Books
                    .AsNoTracking()
                    .FirstOrDefaultAsync(b => b.BookId == bookId);

                if (book == null)
                {
                    return Json(new { success = false, message = "Book not found" });
                }

                var isAvailable = book.Quantity > 0;
                var status = book.Quantity == 0 ? "unavailable" :
                            book.Quantity <= 2 ? "limited" : "available";

                var message = book.Quantity == 0 ? "Not available" :
                             book.Quantity == 1 ? "Only 1 copy left!" :
                             book.Quantity <= 2 ? $"Only {book.Quantity} copies left!" :
                             $"{book.Quantity} copies available";

                _logger.LogInformation("📊 Book {BookId} availability: {Quantity} copies, status: {Status}",
                    bookId, book.Quantity, status);

                return Json(new
                {
                    success = true,
                    isAvailable,
                    currentQuantity = book.Quantity,
                    status,
                    message
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error checking availability for book {BookId}", bookId);
                return Json(new { success = false, message = "Error checking availability" });
            }
        }

        // 🔒 NEW: Atomic borrow operation menggunakan optimistic locking
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BorrowBookAtomic(int id)
        {
            var maxRetries = 3;
            var retryDelay = 100; // milliseconds

            try
            {
                var currentUserId = GetCurrentUserId();
                if (currentUserId == null)
                {
                    return Json(new { success = false, message = "Please log in to borrow books." });
                }

                _logger.LogInformation("🎯 Atomic borrow attempt: User {UserId} requesting Book {BookId}", currentUserId, id);

                for (int attempt = 1; attempt <= maxRetries; attempt++)
                {
                    try
                    {
                        _logger.LogInformation("🔄 Attempt {Attempt}/{MaxRetries} for Book {BookId}", attempt, maxRetries, id);

                        using var transaction = await _context.Database.BeginTransactionAsync();

                        try
                        {
                            // Get book dengan locking untuk race condition protection
                            var book = await _context.Books
                                .FirstOrDefaultAsync(b => b.BookId == id);

                            if (book == null)
                            {
                                return Json(new { success = false, message = "Book not found." });
                            }

                            // Validasi availability
                            if (book.Quantity <= 0)
                            {
                                return Json(new { success = false, message = $"❌ Book '{book.Title}' is not available for borrowing." });
                            }

                            // Check if user already has pending/borrowed this book
                            var existingBorrow = await _context.BorrowTransactions
                                .Where(bt => bt.BookId == id && bt.UserId == currentUserId.Value &&
                                           (bt.Status == "Pending" || bt.Status == "Approved" || bt.Status == "Borrowed"))
                                .FirstOrDefaultAsync();

                            if (existingBorrow != null)
                            {
                                return Json(new { success = false, message = "You already have this book borrowed or have a pending request." });
                            }

                            // Check borrowing limit (max 5 books)
                            var currentBorrowedCount = await _context.BorrowTransactions
                                .Where(bt => bt.UserId == currentUserId.Value &&
                                           (bt.Status == "Approved" || bt.Status == "Borrowed"))
                                .CountAsync();

                            if (currentBorrowedCount >= 5)
                            {
                                return Json(new { success = false, message = "You have reached the maximum limit of borrowed books (5)." });
                            }

                            _logger.LogInformation("📚 Book '{Title}' has {Quantity} copies available", book.Title, book.Quantity);

                            // Create transaction record
                            var currentTimeUTC = DateTime.UtcNow;
                            var currentTimeWIB = ConvertUTCToWIB(currentTimeUTC);

                            var borrowTransaction = new BorrowTransaction
                            {
                                BookId = id,
                                UserId = currentUserId.Value,
                                BorrowDate = currentTimeUTC, // Store as UTC
                                DueDate = currentTimeUTC.AddDays(14),
                                Status = "Pending"
                            };

                            _context.BorrowTransactions.Add(borrowTransaction);

                            // Decrease quantity (this will trigger optimistic concurrency check if RowVersion exists)
                            book.Quantity -= 1;

                            _logger.LogInformation("⚡ Saving changes: New quantity will be {NewQuantity}", book.Quantity);

                            // Save changes - will throw DbUpdateConcurrencyException if conflict
                            await _context.SaveChangesAsync();

                            // Commit transaction
                            await transaction.CommitAsync();

                            _logger.LogInformation("✅ SUCCESS: Created transaction {TransactionId}, Book quantity now: {Quantity}",
                                borrowTransaction.TransactionId, book.Quantity);

                            return Json(new
                            {
                                success = true,
                                transactionId = borrowTransaction.TransactionId,
                                message = $"✅ Borrow request submitted! Transaction ID: {borrowTransaction.TransactionId}. Please wait for admin approval."
                            });
                        }
                        catch (DbUpdateConcurrencyException)
                        {
                            await transaction.RollbackAsync();
                            _logger.LogWarning("⚠️ Concurrency conflict on attempt {Attempt} - another user modified the book", attempt);

                            if (attempt == maxRetries)
                            {
                                return Json(new { success = false, message = "Unable to process request due to high demand. Please try again." });
                            }

                            // Wait before retry with exponential backoff
                            await Task.Delay(retryDelay * attempt);
                            continue;
                        }
                        catch (Exception)
                        {
                            await transaction.RollbackAsync();
                            throw;
                        }
                    }
                    catch (DbUpdateConcurrencyException)
                    {
                        _logger.LogWarning("⚠️ Concurrency conflict on attempt {Attempt}", attempt);

                        if (attempt == maxRetries)
                        {
                            return Json(new { success = false, message = "Unable to process request due to high demand. Please try again." });
                        }

                        await Task.Delay(retryDelay * attempt);
                    }
                }

                return Json(new { success = false, message = "Failed to create borrow request after multiple attempts." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Unexpected error during atomic borrow for User {UserId}, Book {BookId}", GetCurrentUserId(), id);
                return Json(new { success = false, message = "An unexpected error occurred. Please try again later." });
            }
        }

        // Keep your existing BorrowBook GET method
        public async Task<IActionResult> BorrowBook(int id)
        {
            var currentTimeWIB = GetCurrentWIBTime();
            var currentTimeUTC = DateTime.UtcNow;

            Console.WriteLine($"=== BORROW BOOK REQUEST ===");
            Console.WriteLine($"User: {User.Identity?.Name}");
            Console.WriteLine($"Time UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"Time WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
            Console.WriteLine($"Book ID: {id}");

            var book = await _context.Books
                .Include(b => b.BookCategories)
                .ThenInclude(bc => bc.Category)
                .FirstOrDefaultAsync(b => b.BookId == id);

            if (book == null)
            {
                Console.WriteLine($"❌ Book not found: {id}");
                TempData["ErrorMessage"] = "Book not found.";
                return RedirectToAction("Index", "Books");
            }

            Console.WriteLine($"✅ Book found: '{book.Title}' (Quantity: {book.Quantity})");

            if (book.Quantity <= 0)
            {
                Console.WriteLine($"❌ Book not available (Quantity: {book.Quantity})");
                TempData["ErrorMessage"] = "This book is currently not available for borrowing.";
                return RedirectToAction("Details", "Books", new { id = id });
            }

            var currentUserId = GetCurrentUserId();
            if (currentUserId == null)
            {
                Console.WriteLine($"❌ User not authenticated");
                return RedirectToAction("Login", "Account");
            }

            // Check if user already has this book borrowed
            var existingBorrow = await _context.BorrowTransactions
                .Where(bt => bt.BookId == id && bt.UserId == currentUserId.Value &&
                           (bt.Status == "Pending" || bt.Status == "Approved" || bt.Status == "Borrowed"))
                .FirstOrDefaultAsync();

            if (existingBorrow != null)
            {
                var existingBorrowWIB = ConvertUTCToWIB(existingBorrow.BorrowDate);
                Console.WriteLine($"❌ User already has this book (Status: {existingBorrow.Status})");
                TempData["ErrorMessage"] = "You have already borrowed this book or have a pending request.";
                return RedirectToAction("Details", "Books", new { id = id });
            }

            // Check user's current borrowed books limit
            var currentBorrowedCount = await _context.BorrowTransactions
                .Where(bt => bt.UserId == currentUserId.Value &&
                           (bt.Status == "Approved" || bt.Status == "Borrowed"))
                .CountAsync();

            if (currentBorrowedCount >= 5)
            {
                Console.WriteLine($"❌ User reached borrow limit (5 books)");
                TempData["ErrorMessage"] = "You have reached the maximum limit of borrowed books (5).";
                return RedirectToAction("Index");
            }

            Console.WriteLine($"✅ All checks passed, showing borrow form");
            return View(book);
        }

        // POST: Borrow/BorrowBook - Updated with WIB support
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BorrowBook(int bookId, string? notes)
        {
            var currentTimeUTC = DateTime.UtcNow;
            var currentTimeWIB = ConvertUTCToWIB(currentTimeUTC);

            Console.WriteLine($"=== POST BORROW BOOK ===");
            Console.WriteLine($"User: {User.Identity?.Name}");
            Console.WriteLine($"Book ID: {bookId}");
            Console.WriteLine($"Notes: {notes ?? "No notes"}");

            var book = await _context.Books.FindAsync(bookId);
            if (book == null || book.Quantity <= 0)
            {
                TempData["ErrorMessage"] = "Book is not available for borrowing.";
                return RedirectToAction("Index", "Books");
            }

            var currentUserId = GetCurrentUserId();
            if (currentUserId == null)
            {
                return RedirectToAction("Login", "Account");
            }

            try
            {
                // ✅ SOLUTION: Use EF Core directly
                var transaction = new BorrowTransaction
                {
                    BookId = bookId,
                    UserId = currentUserId.Value,
                    BorrowDate = currentTimeWIB, // ✅ Store WIB
                    DueDate = currentTimeWIB.AddDays(14),
                    Status = "Pending",
                    Notes = notes  // ✅ Notes langsung tersimpan
                };

                // Add to context and save
                _context.BorrowTransactions.Add(transaction);
                await _context.SaveChangesAsync();

                // Get the generated transaction ID
                var transactionId = transaction.TransactionId;

                Console.WriteLine($"✅ Borrow request created successfully:");
                Console.WriteLine($"    Transaction ID: {transactionId}");
                Console.WriteLine($"    User Notes: {notes ?? "No notes"}");

                TempData["SuccessMessage"] = $"Your borrow request for '{book.Title}' has been submitted.";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error creating borrow transaction: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while processing your request.";
                return RedirectToAction("BorrowBook", new { id = bookId });
            }
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApproveRequest(int transactionId, string? adminNotes)
        {
            var currentTimeUTC = DateTime.UtcNow;
            var currentTimeWIB = ConvertUTCToWIB(currentTimeUTC);

            try
            {
                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

                if (transaction == null)
                {
                    TempData["ErrorMessage"] = "Transaction not found.";
                    return RedirectToAction("PendingRequests");
                }

                if (transaction.Status != "Pending")
                {
                    TempData["ErrorMessage"] = "Only pending requests can be approved.";
                    return RedirectToAction("PendingRequests");
                }

                if (transaction.Book?.Quantity <= 0)
                {
                    TempData["ErrorMessage"] = "Book is not available for borrowing.";
                    return RedirectToAction("PendingRequests");
                }

                var currentUserId = GetCurrentUserId();
                if (currentUserId == null)
                {
                    return RedirectToAction("Login", "Account");
                }

                // ✅ Update transaction - REMOVE ConfirmationDate
                transaction.Status = "Approved";
                transaction.AdminId = currentUserId.Value;
                // ❌ REMOVE THIS LINE: transaction.ConfirmationDate = currentTimeUTC;

                // ✅ Append admin decision to existing notes
                var adminDecision = $"\n\n[APPROVED by {User.Identity?.Name} at {currentTimeWIB:yyyy-MM-dd HH:mm} WIB]";
                if (!string.IsNullOrEmpty(adminNotes))
                    adminDecision += $"\nAdmin notes: {adminNotes}";

                transaction.Notes = (transaction.Notes ?? "") + adminDecision;

                // Decrease book quantity
                transaction.Book!.Quantity--;

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Request for '{transaction.Book?.Title}' approved.";
                return RedirectToAction("PendingRequests");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error approving request: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while approving the request.";
                return RedirectToAction("PendingRequests");
            }
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RejectRequest(int transactionId, string rejectionReason, string? customReason)
        {
            var currentTimeUTC = DateTime.UtcNow;
            var currentTimeWIB = ConvertUTCToWIB(currentTimeUTC);

            try
            {
                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

                if (transaction == null)
                {
                    TempData["ErrorMessage"] = "Transaction not found.";
                    return RedirectToAction("PendingRequests");
                }

                if (transaction.Status != "Pending")
                {
                    TempData["ErrorMessage"] = "Only pending requests can be rejected.";
                    return RedirectToAction("PendingRequests");
                }

                var currentUserId = GetCurrentUserId();
                if (currentUserId == null)
                {
                    return RedirectToAction("Login", "Account");
                }

                // Determine final rejection reason
                var finalReason = rejectionReason == "Other"
                    ? customReason?.Trim()
                    : rejectionReason;

                if (string.IsNullOrEmpty(finalReason))
                {
                    TempData["ErrorMessage"] = "Rejection reason is required.";
                    return RedirectToAction("PendingRequests");
                }

                // ✅ Update transaction - REMOVE ConfirmationDate
                transaction.Status = "Rejected";
                transaction.AdminId = currentUserId.Value;
                // ❌ REMOVE THIS LINE: transaction.ConfirmationDate = currentTimeUTC;

                // ✅ Append rejection to existing notes
                var rejectionDecision = $"\n\n[REJECTED by {User.Identity?.Name} at {currentTimeWIB:yyyy-MM-dd HH:mm} WIB]";
                rejectionDecision += $"\nReason: {finalReason}";

                transaction.Notes = (transaction.Notes ?? "") + rejectionDecision;

                await _context.SaveChangesAsync();

                TempData["SuccessMessage"] = $"Request for '{transaction.Book?.Title}' rejected.";
                return RedirectToAction("PendingRequests");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error rejecting request: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while rejecting the request.";
                return RedirectToAction("PendingRequests");
            }
        }
        // GET: Borrow/Cancel/5 - Updated with WIB support
        public async Task<IActionResult> Cancel(int id)
        {
            var currentTimeWIB = GetCurrentWIBTime();
            var currentTimeUTC = DateTime.UtcNow;

            var transaction = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .Include(bt => bt.User)
                .FirstOrDefaultAsync(bt => bt.TransactionId == id);

            if (transaction == null)
            {
                TempData["ErrorMessage"] = "Transaction not found.";
                return RedirectToAction("Index");
            }

            var currentUserId = GetCurrentUserId();
            if (transaction.UserId != currentUserId && !IsAdminUser())
            {
                TempData["ErrorMessage"] = "You can only cancel your own pending requests.";
                return RedirectToAction("Index");
            }

            if (transaction.Status != "Pending")
            {
                Console.WriteLine($"❌ Cannot cancel non-pending transaction: {transaction.Status}");
                TempData["ErrorMessage"] = "Only pending requests can be cancelled.";
                return RedirectToAction("Index");
            }

            // Calculate time remaining before auto-cancel (1 minute for testing)
            var timeCreatedUTC = transaction.BorrowDate;
            var timeCreatedWIB = ConvertUTCToWIB(timeCreatedUTC);
            var autoCancelTimeUTC = timeCreatedUTC.AddMinutes(1); // 1 minute for testing
            var autoCancelTimeWIB = ConvertUTCToWIB(autoCancelTimeUTC);
            var secondsRemaining = Math.Max(0, (autoCancelTimeUTC - currentTimeUTC).TotalSeconds);
            var minutesRemaining = secondsRemaining / 60.0;

            ViewBag.MinutesRemaining = minutesRemaining;
            ViewBag.SecondsRemaining = secondsRemaining;
            ViewBag.AutoCancelTimeUTC = autoCancelTimeUTC;
            ViewBag.AutoCancelTimeWIB = autoCancelTimeWIB;

            Console.WriteLine($"✅ Showing cancel form for transaction {id}:");
            Console.WriteLine($"    Book: '{transaction.Book?.Title}'");
            Console.WriteLine($"    Created UTC: {timeCreatedUTC:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"    Created WIB: {timeCreatedWIB:yyyy-MM-dd HH:mm:ss} WIB");
            Console.WriteLine($"    Auto-cancel UTC: {autoCancelTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"    Auto-cancel WIB: {autoCancelTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
            Console.WriteLine($"    Remaining: {secondsRemaining:F0} seconds ({minutesRemaining:F2} minutes)");

            return View(transaction);
        }

        // POST: Borrow/Cancel - Updated with WIB support
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelConfirmed(int transactionId, string? reason)
        {
            var currentTimeWIB = GetCurrentWIBTime();
            var currentTimeUTC = DateTime.UtcNow;

            Console.WriteLine($"=== CONFIRM CANCEL ===");
            Console.WriteLine($"User: {User.Identity?.Name}");
            Console.WriteLine($"Time UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"Time WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
            Console.WriteLine($"Transaction ID: {transactionId}");
            Console.WriteLine($"Reason: {reason ?? "No reason provided"}");

            var transaction = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

            if (transaction == null || transaction.Status != "Pending")
            {
                Console.WriteLine($"❌ Invalid transaction or status: {transaction?.Status ?? "Not found"}");
                TempData["ErrorMessage"] = "Invalid transaction or already processed.";
                return RedirectToAction("Index");
            }

            var currentUserId = GetCurrentUserId();
            if (transaction.UserId != currentUserId && !IsAdminUser())
            {
                Console.WriteLine($"❌ Unauthorized cancel by user {currentUserId}");
                TempData["ErrorMessage"] = "Unauthorized action.";
                return RedirectToAction("Index");
            }

            try
            {
                // Manual cancel using service
                using var scope = _serviceProvider.CreateScope();
                var borrowService = scope.ServiceProvider.GetRequiredService<BorrowService>();

                await borrowService.ManualCancelTransactionAsync(
                    transactionId,
                    reason ?? "Cancelled by user",
                    currentUserId!.Value
                );

                Console.WriteLine($"✅ Transaction {transactionId} cancelled successfully:");
                Console.WriteLine($"    Book: '{transaction.Book?.Title}'");
                Console.WriteLine($"    Cancelled UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"    Cancelled WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
                Console.WriteLine($"    Reason: {reason ?? "User cancellation"}");

                TempData["SuccessMessage"] = $"Borrow request for '{transaction.Book?.Title}' has been cancelled.";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error cancelling transaction: {ex.Message}");
                TempData["ErrorMessage"] = "An error occurred while cancelling the request.";
                return RedirectToAction("Cancel", new { id = transactionId });
            }
        }

        // POST: AJAX Cancel Request - Updated with WIB support
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CancelRequest(int id)
        {
            var currentTimeWIB = GetCurrentWIBTime();
            var currentTimeUTC = DateTime.UtcNow;

            Console.WriteLine($"=== AJAX CANCEL REQUEST ===");
            Console.WriteLine($"User: {User.Identity?.Name}");
            Console.WriteLine($"Time UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"Time WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
            Console.WriteLine($"Transaction ID: {id}");

            try
            {
                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == id);

                if (transaction == null)
                {
                    Console.WriteLine($"❌ Transaction not found: {id}");
                    return Json(new { success = false, message = "Transaction not found." });
                }

                var currentUserId = GetCurrentUserId();
                if (currentUserId == null)
                {
                    Console.WriteLine($"❌ User not authenticated");
                    return Json(new { success = false, message = "User not authenticated." });
                }

                // Check authorization
                if (transaction.UserId != currentUserId && !IsAdminUser())
                {
                    Console.WriteLine($"❌ Unauthorized cancel attempt by user {currentUserId} for transaction {id}");
                    return Json(new { success = false, message = "You can only cancel your own pending requests." });
                }

                // Check if transaction can be cancelled
                if (transaction.Status != "Pending")
                {
                    Console.WriteLine($"❌ Cannot cancel non-pending transaction: {transaction.Status}");
                    return Json(new { success = false, message = "Only pending requests can be cancelled." });
                }

                // Check if transaction is still within cancellation window
                var timeCreated = transaction.BorrowDate;
                var timeCreatedWIB = ConvertUTCToWIB(timeCreated);
                var autoCancelTime = timeCreated.AddMinutes(1); // 1 minute for testing
                var autoCancelTimeWIB = ConvertUTCToWIB(autoCancelTime);
                var secondsRemaining = (autoCancelTime - currentTimeUTC).TotalSeconds;

                if (secondsRemaining <= 0)
                {
                    Console.WriteLine($"❌ Transaction already expired for manual cancel");
                    Console.WriteLine($"    Created: {timeCreatedWIB:HH:mm:ss} WIB");
                    Console.WriteLine($"    Should expire: {autoCancelTimeWIB:HH:mm:ss} WIB");
                    Console.WriteLine($"    Current: {currentTimeWIB:HH:mm:ss} WIB");
                    return Json(new { success = false, message = "This request has already expired and will be auto-cancelled." });
                }

                Console.WriteLine($"✅ Cancelling transaction with {secondsRemaining:F0} seconds remaining");
                Console.WriteLine($"    Book: '{transaction.Book?.Title}'");
                Console.WriteLine($"    Created: {timeCreatedWIB:HH:mm:ss} WIB");
                Console.WriteLine($"    Expires: {autoCancelTimeWIB:HH:mm:ss} WIB");

                // Manual cancel using service
                using var scope = _serviceProvider.CreateScope();
                var borrowService = scope.ServiceProvider.GetRequiredService<BorrowService>();

                await borrowService.ManualCancelTransactionAsync(
                    id,
                    $"Cancelled manually by user via countdown timer at {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB",
                    currentUserId.Value
                );

                Console.WriteLine($"✅ Transaction {id} cancelled successfully via AJAX");
                Console.WriteLine($"    Cancelled at: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");

                return Json(new
                {
                    success = true,
                    message = $"Your request for '{transaction.Book?.Title}' has been cancelled successfully.",
                    bookTitle = transaction.Book?.Title,
                    cancelledAt = currentTimeWIB.ToString("HH:mm:ss")
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error in AJAX cancel request: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");

                return Json(new
                {
                    success = false,
                    message = "An error occurred while cancelling the request. Please try again."
                });
            }
        }

        // GET: Check Transaction Status - Updated with WIB support
        [HttpGet]
        public async Task<IActionResult> CheckTransactionStatus(int id)
        {
            var currentTimeWIB = GetCurrentWIBTime();
            var currentTimeUTC = DateTime.UtcNow;

            Console.WriteLine($"=== CHECK TRANSACTION STATUS ===");
            Console.WriteLine($"User: {User.Identity?.Name}");
            Console.WriteLine($"Time UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"Time WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
            Console.WriteLine($"Transaction ID: {id}");

            try
            {
                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == id);

                if (transaction == null)
                {
                    return Json(new { success = false, message = "Transaction not found." });
                }

                var currentUserId = GetCurrentUserId();
                if (transaction.UserId != currentUserId && !IsAdminUser())
                {
                    return Json(new { success = false, message = "Unauthorized." });
                }

                // Calculate remaining time
                var timeCreated = transaction.BorrowDate;
                var timeCreatedWIB = ConvertUTCToWIB(timeCreated);
                var autoCancelTime = timeCreated.AddMinutes(1); // 1 minute for testing
                var autoCancelTimeWIB = ConvertUTCToWIB(autoCancelTime);
                var remainingSeconds = Math.Max(0, (autoCancelTime - currentTimeUTC).TotalSeconds);

                Console.WriteLine($"✅ Transaction {id} status check:");
                Console.WriteLine($"    Status: {transaction.Status}");
                Console.WriteLine($"    Book: '{transaction.Book?.Title}'");
                Console.WriteLine($"    Created: {timeCreatedWIB:HH:mm:ss} WIB");
                Console.WriteLine($"    Expires: {autoCancelTimeWIB:HH:mm:ss} WIB");
                Console.WriteLine($"    Remaining: {remainingSeconds:F0} seconds");

                return Json(new
                {
                    success = true,
                    status = transaction.Status,
                    remainingSeconds = (int)remainingSeconds,
                    bookTitle = transaction.Book?.Title,
                    canCancel = transaction.Status == "Pending" && remainingSeconds > 0,
                    createdWIB = timeCreatedWIB.ToString("HH:mm:ss"),
                    expiresWIB = autoCancelTimeWIB.ToString("HH:mm:ss")
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error checking transaction status: {ex.Message}");
                return Json(new { success = false, message = "Error checking status." });
            }
        }

        // GET: Get Pending Count - Updated with WIB logging
        [HttpGet]
        public async Task<IActionResult> GetPendingCount()
        {
            var currentTimeWIB = GetCurrentWIBTime();

            try
            {
                var currentUserId = GetCurrentUserId();
                if (currentUserId == null)
                {
                    return Json(new { success = false, count = 0 });
                }

                var pendingCount = await _context.BorrowTransactions
                    .Where(bt => bt.UserId == currentUserId.Value && bt.Status == "Pending")
                    .CountAsync();

                Console.WriteLine($"📊 Pending count check at {currentTimeWIB:HH:mm:ss} WIB: {pendingCount} transactions");

                return Json(new { success = true, count = pendingCount });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error getting pending count: {ex.Message}");
                return Json(new { success = false, count = 0 });
            }
        }

        // GET: Borrow/Return/5 - Updated with WIB logging
        public async Task<IActionResult> Return(int id)
        {
            var currentTimeWIB = GetCurrentWIBTime();

            Console.WriteLine($"=== RETURN BOOK REQUEST ===");
            Console.WriteLine($"User: {User.Identity?.Name} at {currentTimeWIB:HH:mm:ss} WIB");
            Console.WriteLine($"Transaction ID: {id}");

            var transaction = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .Include(bt => bt.User)
                .FirstOrDefaultAsync(bt => bt.TransactionId == id);

            if (transaction == null)
            {
                Console.WriteLine($"❌ Transaction not found: {id}");
                TempData["ErrorMessage"] = "Transaction not found.";
                return RedirectToAction("Index");
            }

            var currentUserId = GetCurrentUserId();
            if (transaction.UserId != currentUserId && !IsAdminUser())
            {
                Console.WriteLine($"❌ Unauthorized return attempt");
                TempData["ErrorMessage"] = "You can only return your own borrowed books.";
                return RedirectToAction("Index");
            }

            if (transaction.Status != "Borrowed")
            {
                Console.WriteLine($"❌ Cannot return book with status: {transaction.Status}");
                TempData["ErrorMessage"] = "This book is not currently borrowed or has already been returned.";
                return RedirectToAction("Index");
            }

            var borrowTimeWIB = ConvertUTCToWIB(transaction.BorrowDate);
            var dueTimeWIB = ConvertUTCToWIB(transaction.DueDate);

            Console.WriteLine($"✅ Showing return form:");
            Console.WriteLine($"    Book: '{transaction.Book?.Title}'");
            Console.WriteLine($"    Borrowed: {borrowTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
            Console.WriteLine($"    Due: {dueTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");

            return View(transaction);
        }
        /// <summary>
        /// 🔧 ADD: AJAX Return Book Method for user self-return
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> ReturnBook(int id)
        {
            try
            {
                var currentTimeUTC = DateTime.UtcNow;
                var currentTimeWIB = ConvertUTCToWIB(currentTimeUTC);
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"🔄 AJAX RETURN BOOK REQUEST");
                Console.WriteLine($"📅 Time UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"📅 Time WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
                Console.WriteLine($"👤 User: {currentUser}");
                Console.WriteLine($"🎯 Transaction ID: {id}");

                // Get current user
                var currentUserId = GetCurrentUserId();
                if (currentUserId == null)
                {
                    Console.WriteLine($"❌ User not authenticated: {currentUser}");
                    return Json(new { success = false, message = "User not authenticated" });
                }

                // Get transaction
                var transaction = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .FirstOrDefaultAsync(bt => bt.TransactionId == id && bt.UserId == currentUserId.Value);

                if (transaction == null)
                {
                    Console.WriteLine($"❌ Transaction not found or not owned by user: {id}");
                    return Json(new { success = false, message = "Transaction not found or you don't have permission" });
                }

                if (transaction.Status != "Borrowed")
                {
                    Console.WriteLine($"❌ Invalid status for return: {transaction.Status}");
                    return Json(new { success = false, message = $"Cannot return book with status: {transaction.Status}. Expected: Borrowed" });
                }

                Console.WriteLine($"📚 Returning book: '{transaction.Book?.Title}'");
                Console.WriteLine($"👤 User: {transaction.User?.Username}");
                Console.WriteLine($"📅 Original borrow date: {ConvertUTCToWIB(transaction.BorrowDate):yyyy-MM-dd HH:mm:ss} WIB");

                // Update transaction
                transaction.Status = "Returned";
                transaction.ReturnDate = currentTimeUTC; // Store as UTC in database

                // Add return note
                var returnNote = $"Self-returned by user on {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB";
                transaction.Notes = string.IsNullOrEmpty(transaction.Notes)
                    ? returnNote
                    : $"{transaction.Notes} | {returnNote}";

                // Increase book quantity
                if (transaction.Book != null)
                {
                    transaction.Book.Quantity++;
                    Console.WriteLine($"📈 Book quantity increased to: {transaction.Book.Quantity}");
                }

                await _context.SaveChangesAsync();

                // Calculate borrow duration
                var borrowDuration = currentTimeUTC - transaction.BorrowDate;
                var borrowTimeWIB = ConvertUTCToWIB(transaction.BorrowDate);

                Console.WriteLine($"✅ Book returned successfully via AJAX");
                Console.WriteLine($"📊 Final status: {transaction.Status}");
                Console.WriteLine($"📅 Return date UTC: {transaction.ReturnDate:yyyy-MM-dd HH:mm:ss}");
                Console.WriteLine($"📅 Return date WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss}");
                Console.WriteLine($"⏱️ Borrow duration: {borrowDuration.Days} days, {borrowDuration.Hours} hours");

                return Json(new
                {
                    success = true,
                    message = $"Book '{transaction.Book?.Title}' returned successfully!",
                    bookTitle = transaction.Book?.Title,
                    borrowedDate = borrowTimeWIB.ToString("yyyy-MM-dd HH:mm"),
                    returnedDate = currentTimeWIB.ToString("yyyy-MM-dd HH:mm"),
                    duration = $"{borrowDuration.Days} days"
                });
            }
            catch (Exception ex)
            {
                var currentTimeUTC = DateTime.UtcNow;
                var currentTimeWIB = ConvertUTCToWIB(currentTimeUTC);
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"❌ ERROR returning book via AJAX:");
                Console.WriteLine($"   User: {currentUser}");
                Console.WriteLine($"   Transaction ID: {id}");
                Console.WriteLine($"   Time UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss}");
                Console.WriteLine($"   Time WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss}");
                Console.WriteLine($"   Message: {ex.Message}");
                Console.WriteLine($"   Stack: {ex.StackTrace}");

                return Json(new
                {
                    success = false,
                    message = "Error returning book. Please try again or contact admin.",
                    error = ex.Message
                });
            }
        }
        // POST: Borrow/Return - Updated with WIB logging
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Return(int transactionId, string? returnNotes)
        {
            var currentTimeWIB = GetCurrentWIBTime();
            var currentTimeUTC = DateTime.UtcNow;

            Console.WriteLine($"=== POST RETURN BOOK ===");
            Console.WriteLine($"User: {User.Identity?.Name}");
            Console.WriteLine($"Time UTC: {currentTimeUTC:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"Time WIB: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
            Console.WriteLine($"Transaction ID: {transactionId}");
            Console.WriteLine($"Return Notes: {returnNotes ?? "No notes"}");

            var transaction = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

            if (transaction == null || transaction.Status != "Borrowed")
            {
                Console.WriteLine($"❌ Invalid transaction or status: {transaction?.Status ?? "Not found"}");
                TempData["ErrorMessage"] = "Invalid transaction or book already returned.";
                return RedirectToAction("Index");
            }

            var currentUserId = GetCurrentUserId();
            if (transaction.UserId != currentUserId && !IsAdminUser())
            {
                Console.WriteLine($"❌ Unauthorized return attempt");
                TempData["ErrorMessage"] = "Unauthorized action.";
                return RedirectToAction("Index");
            }

            try
            {
                // Get admin ID if current user is admin, otherwise use transaction user
                var adminId = IsAdminUser() ? currentUserId!.Value : transaction.UserId;

                // Use stored procedure to return book
                await _context.ReturnBookAsync(transactionId, adminId);

                var borrowTimeWIB = ConvertUTCToWIB(transaction.BorrowDate);
                var borrowDuration = currentTimeUTC - transaction.BorrowDate;

                Console.WriteLine($"✅ Book returned successfully:");
                Console.WriteLine($"    Book: '{transaction.Book?.Title}'");
                Console.WriteLine($"    Borrowed: {borrowTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
                Console.WriteLine($"    Returned: {currentTimeWIB:yyyy-MM-dd HH:mm:ss} WIB");
                Console.WriteLine($"    Duration: {borrowDuration.Days} days, {borrowDuration.Hours} hours");
                Console.WriteLine($"    Return Notes: {returnNotes ?? "No notes"}");

                TempData["SuccessMessage"] = $"'{transaction.Book?.Title}' has been successfully returned. Thank you!";
                return RedirectToAction("Index");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error returning book: {ex.Message}");
                Console.WriteLine($"Stack trace: {ex.StackTrace}");
                TempData["ErrorMessage"] = "An error occurred while processing the return. Please try again.";
                return RedirectToAction("Return", new { id = transactionId });
            }
        }

        private int? GetCurrentUserId()
        {
            if (User?.Identity?.Name != null)
            {
                var user = _context.Users.FirstOrDefault(u => u.Username == User.Identity.Name);
                return user?.UserId;
            }
            return null;
        }

        private bool IsAdminUser()
        {
            return User?.IsInRole("Admin") == true || User?.IsInRole("Superadmin") == true;
        }
    }
}