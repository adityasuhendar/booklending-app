using BookLendingApp.Data;
using BookLendingApp.Models;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using static BookLendingApp.Data.BookLendingDbContext;

namespace BookLendingApp.Services
{
    public class BorrowService
    {
        private readonly BookLendingDbContext _context;
        private readonly DateTime _serviceStartTime;

        public BorrowService(BookLendingDbContext context)
        {
            _context = context;
            _serviceStartTime = DateTime.UtcNow;
        }

        /// <summary>
        /// 🔧 FIXED: Get current UTC time accurately
        /// </summary>
        private DateTime GetCurrentUTCTime()
        {
            return DateTime.UtcNow;
        }

        /// <summary>
        /// 🔧 FIXED: Get current WIB time (UTC + 7)
        /// </summary>
        private DateTime GetCurrentWIBTime()
        {
            return DateTime.UtcNow.AddHours(7);
        }

        /// <summary>
        /// 🔧 FIXED: Convert database WIB (stored as UTC) to real UTC
        /// </summary>
        private DateTime ConvertDBTimeToRealUTC(DateTime dbTime)
        {
            return dbTime.AddHours(-7);
        }

        public async Task<int> CreateBorrowRequestAsync(int bookId, int userId)
        {
            try
            {
                // ✅ CHANGE: Store WIB instead of UTC
                var currentWIB = GetCurrentWIBTime(); // This will be stored as WIB

                var transaction = new BorrowTransaction
                {
                    BookId = bookId,
                    UserId = userId,
                    BorrowDate = currentWIB,  // ✅ Store WIB time
                    DueDate = currentWIB.AddDays(14),
                    Status = "Pending"
                };

                Console.WriteLine($"📝 Creating borrow request: Book {bookId} for User {userId}");
                Console.WriteLine($"   Stored as WIB: {currentWIB:yyyy-MM-dd HH:mm:ss} WIB");

                var transactionId = await _context.CreateBorrowTransactionAsync(transaction);
                Console.WriteLine($"✅ Borrow request created with ID: {transactionId}");

                return transactionId;
            }
            catch (SqlException ex)
            {
                Console.WriteLine($"❌ SQL Error creating borrow request: {ex.Message}");
                if (ex.Message.Contains("Book is not available for borrowing"))
                {
                    throw new InvalidOperationException("This book is not available for borrowing.");
                }
                throw;
            }
        }

        public async Task ConfirmBorrowRequestAsync(int transactionId, int adminId, bool isApproved)
        {
            string status = isApproved ? "Approved" : "Rejected";
            Console.WriteLine($"👨‍💼 Admin {adminId} {(isApproved ? "approving" : "rejecting")} transaction {transactionId}");

            await _context.ConfirmTransactionAsync(transactionId, adminId, status);
            Console.WriteLine($"✅ Transaction {transactionId} status updated to: {status}");
        }

        public async Task ReturnBookAsync(int transactionId, int adminId)
        {
            Console.WriteLine($"📚 Processing return for transaction {transactionId} by admin {adminId}");
            await _context.ReturnBookAsync(transactionId, adminId);
            Console.WriteLine($"✅ Book returned successfully for transaction {transactionId}");
        }

        public async Task<List<OverdueBookDetails>> GetOverdueBooksAsync()
        {
            var overdueBooks = await _context.GetOverdueBooksAsync();
            Console.WriteLine($"📊 Found {overdueBooks.Count} overdue books");
            return overdueBooks;
        }

        public async Task<List<UserBorrowingReport>> GetUserBorrowingHistoryAsync(int userId, string? nameFilter = null)
        {
            var history = await _context.GetUserBorrowingReportAsync(userId, nameFilter);
            Console.WriteLine($"📋 Retrieved {history.Count} borrowing records for user {userId}");
            return history;
        }

        public async Task MarkOverdueTransactionsAsync()
        {
            await _context.MarkTransactionsOverdueAsync();
            Console.WriteLine($"✅ Overdue transactions marked successfully");
        }

        // ⚡ OPTIMIZED: Streamlined auto-cancel method for Timer service
        public async Task<int> CancelPendingTransactionsInMinutesAsync(int minuteLimit = 1)
        {
            var currentUTC = GetCurrentUTCTime();
            var currentWIB = GetCurrentWIBTime();

            try
            {
                // ✅ KEMBALIKAN KE LOGIC ASLI
                var cutoffTimeRealUTC = currentUTC.AddMinutes(-minuteLimit);
                var cutoffTimeForDB = cutoffTimeRealUTC.AddHours(7);

                // ✅ KEMBALIKAN KE QUERY ASLI
                var expiredTransactions = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .Where(bt => bt.Status == "Pending" && bt.BorrowDate < cutoffTimeForDB)
                    .ToListAsync();

                if (!expiredTransactions.Any())
                {
                    return 0;
                }

                // Batch update all expired transactions
                foreach (var transaction in expiredTransactions)
                {
                    transaction.Status = "Cancelled";
                    transaction.ReturnDate = currentWIB;

                    // ✅ HANYA UBAH FORMAT NOTES
                    // SEBELUM: transaction.Notes = $"Auto-cancelled after {minuteLimit} minute(s) timeout. Cancelled at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB";
                    // SESUDAH: Append format
                    var autoCancel = $"\n\n[AUTO-CANCELLED at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB]";
                    autoCancel += $"\nReason: Request timeout after {minuteLimit} minute(s)";
                    transaction.Notes = (transaction.Notes ?? "") + autoCancel;

                    // ✅ KEMBALIKAN KE LOGIC ASLI
                    if (transaction.Book != null)
                    {
                        transaction.Book.Quantity += 1;
                    }
                }

                await _context.SaveChangesAsync();

                Console.WriteLine($"🎯 Auto-cancelled {expiredTransactions.Count} transactions at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB");
                return expiredTransactions.Count;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error in auto-cancel: {ex.Message}");
                throw;
            }
        }


        // ⚡ OPTIMIZED: Lightweight pending transactions check for Timer service
        public async Task<List<BorrowTransaction>> GetPendingTransactionsAsync()
        {
            var pending = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .Include(bt => bt.User)
                .Where(bt => bt.Status == "Pending")
                .OrderBy(bt => bt.BorrowDate)
                .ToListAsync();

            return pending;
        }

        // ⚡ NEW: Optimized method to get count only (for performance)
        public async Task<int> GetPendingTransactionsCountAsync()
        {
            var count = await _context.BorrowTransactions
                .CountAsync(bt => bt.Status == "Pending");

            return count;
        }

        // ⚡ NEW: Get pending transactions that are about to expire (for proactive monitoring)
        public async Task<List<BorrowTransaction>> GetPendingTransactionsNearExpiryAsync(int secondsThreshold = 30)
        {
            var currentUTC = GetCurrentUTCTime();
            var cutoffTimeRealUTC = currentUTC.AddSeconds(-secondsThreshold);
            var cutoffTimeForDB = cutoffTimeRealUTC.AddHours(7);

            var nearExpiry = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .Include(bt => bt.User)
                .Where(bt => bt.Status == "Pending" && bt.BorrowDate < cutoffTimeForDB)
                .OrderBy(bt => bt.BorrowDate)
                .ToListAsync();

            return nearExpiry;
        }

        // ⚡ NEW: Cancel specific transaction (for event-driven approach)
        // 🔧 CHANGES NEEDED in BorrowService.cs

        // 2. Update CancelSpecificTransactionAsync method
        public async Task<bool> CancelSpecificTransactionAsync(int transactionId, string reason)
        {
            var transaction = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId && bt.Status == "Pending");

            if (transaction == null)
            {
                return false; // Transaction not found or already processed
            }

            var currentWIB = GetCurrentWIBTime();

            transaction.Status = "Cancelled";
            transaction.ReturnDate = currentWIB;

            // ✅ HANYA UBAH FORMAT NOTES
            // SEBELUM: transaction.Notes = reason;
            // SESUDAH: Append format
            var cancellation = $"\n\n[CANCELLED at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB]";
            cancellation += $"\nReason: {reason}";
            transaction.Notes = (transaction.Notes ?? "") + cancellation;

            // Restore book quantity
            if (transaction.Book != null)
            {
                transaction.Book.Quantity += 1;
            }

            await _context.SaveChangesAsync();
            return true;
        }

        // ⚡ OPTIMIZED: Batch operations for better performance
        public async Task<int> CancelMultipleTransactionsAsync(List<int> transactionIds, string reason)
        {
            var transactions = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .Where(bt => transactionIds.Contains(bt.TransactionId) && bt.Status == "Pending")
                .ToListAsync();

            if (!transactions.Any())
            {
                return 0;
            }

            var currentWIB = GetCurrentWIBTime();

            foreach (var transaction in transactions)
            {
                transaction.Status = "Cancelled";
                transaction.ReturnDate = currentWIB;

                // ✅ HANYA UBAH FORMAT NOTES
                var cancellation = $"\n\n[CANCELLED at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB]";
                cancellation += $"\nReason: {reason}";
                transaction.Notes = (transaction.Notes ?? "") + cancellation;

                if (transaction.Book != null)
                {
                    transaction.Book.Quantity += 1;
                }
            }

            await _context.SaveChangesAsync();
            return transactions.Count;
        }
        // ⚡ PERFORMANCE: Get transaction stats efficiently
        public async Task<(int pending, int approved, int cancelled, int overdue)> GetTransactionStatsAsync()
        {
            var stats = await _context.BorrowTransactions
                .GroupBy(bt => bt.Status)
                .Select(g => new { Status = g.Key, Count = g.Count() })
                .ToListAsync();

            var pending = stats.FirstOrDefault(s => s.Status == "Pending")?.Count ?? 0;
            var approved = stats.FirstOrDefault(s => s.Status == "Approved")?.Count ?? 0;
            var cancelled = stats.FirstOrDefault(s => s.Status == "Cancelled")?.Count ?? 0;
            var overdue = stats.FirstOrDefault(s => s.Status == "Overdue")?.Count ?? 0;

            return (pending, approved, cancelled, overdue);
        }

        // ⚡ PERFORMANCE: Check if book has active transactions
        public async Task<bool> HasActiveTransactionsAsync(int bookId)
        {
            return await _context.BorrowTransactions
                .AnyAsync(bt => bt.BookId == bookId &&
                               (bt.Status == "Approved" || bt.Status == "Pending" || bt.Status == "Overdue"));
        }

        public async Task<List<BorrowTransaction>> GetActiveTransactionsForBookAsync(int bookId)
        {
            var activeTransactions = await _context.BorrowTransactions
                .Include(bt => bt.User)
                .Where(bt => bt.BookId == bookId &&
                            (bt.Status == "Approved" || bt.Status == "Pending" || bt.Status == "Overdue"))
                .ToListAsync();

            return activeTransactions;
        }

        // ⚡ NEW: Health check method for monitoring
        public async Task<object> GetServiceHealthAsync()
        {
            var currentTime = GetCurrentWIBTime();
            var pendingCount = await GetPendingTransactionsCountAsync();
            var nearExpiryCount = (await GetPendingTransactionsNearExpiryAsync()).Count;

            return new
            {
                ServiceName = "BorrowService",
                Timestamp = currentTime,
                TimestampUTC = GetCurrentUTCTime(),
                PendingTransactions = pendingCount,
                NearExpiryTransactions = nearExpiryCount,
                DatabaseConnection = await _context.Database.CanConnectAsync(),
                Status = "Healthy",
                Uptime = DateTime.UtcNow - _serviceStartTime
            };
        }

        // Legacy methods for backward compatibility (streamlined)
        public async Task CancelPendingTransactionsAsync(int hourLimit = 24)
        {
            await _context.CancelPendingTransactionsAsync(hourLimit);
        }

        public async Task<List<BorrowTransaction>> GetPendingTransactionsBeforeDateAsync(DateTime cutoffDate)
        {
            return await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .Include(bt => bt.User)
                .Where(bt => bt.Status == "Pending" && bt.BorrowDate < cutoffDate)
                .ToListAsync();
        }

        public async Task<int> CancelTransactionsAsync(List<BorrowTransaction> transactions)
        {
            if (!transactions.Any()) return 0;

            var currentWIB = GetCurrentWIBTime();

            foreach (var transaction in transactions)
            {
                transaction.Status = "Cancelled";
                transaction.ReturnDate = currentWIB;

                // ✅ HANYA UBAH FORMAT NOTES
                // SEBELUM: transaction.Notes = $"Auto-cancelled after timeout. Cancelled at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB";
                // SESUDAH: Append format
                var autoCancel = $"\n\n[AUTO-CANCELLED at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB]";
                autoCancel += $"\nReason: Request timeout";
                transaction.Notes = (transaction.Notes ?? "") + autoCancel;

                if (transaction.Book != null)
                {
                    transaction.Book.Quantity += 1;
                }
            }

            await _context.SaveChangesAsync();
            return transactions.Count;
        }
        public async Task<int> ManualCancelTransactionAsync(int transactionId, string reason, int cancelledByUserId)
        {
            var transaction = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .Include(bt => bt.User)
                .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

            if (transaction == null)
            {
                throw new InvalidOperationException($"Transaction {transactionId} not found");
            }

            if (transaction.Status != "Pending")
            {
                throw new InvalidOperationException($"Cannot cancel transaction with status: {transaction.Status}");
            }

            var currentWIB = GetCurrentWIBTime();

            transaction.Status = "Cancelled";
            transaction.ReturnDate = currentWIB;

            // ✅ HANYA UBAH FORMAT NOTES
            // SEBELUM: transaction.Notes = $"Manually cancelled by user {cancelledByUserId}: {reason}";
            // SESUDAH: Append format
            var manualCancel = $"\n\n[MANUALLY CANCELLED at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB]";
            manualCancel += $"\nCancelled by User ID: {cancelledByUserId}";
            manualCancel += $"\nReason: {reason}";
            transaction.Notes = (transaction.Notes ?? "") + manualCancel;

            if (transaction.Book != null)
            {
                transaction.Book.Quantity += 1;
            }

            await _context.SaveChangesAsync();
            return transaction.BookId;
        }


        // 6. Update CancelPendingTransactionsInHoursAsync method
        public async Task<int> CancelPendingTransactionsInHoursAsync(int hourLimit = 24)
        {
            var currentUTC = GetCurrentUTCTime();
            var currentWIB = GetCurrentWIBTime();

            try
            {
                Console.WriteLine($"🔍 Checking for transactions older than {hourLimit} hours");

                // ✅ KEMBALIKAN KE LOGIC ASLI yang bekerja 24 jam
                var cutoffTimeRealUTC = currentUTC.AddHours(-hourLimit);
                var cutoffTimeForDB = cutoffTimeRealUTC.AddHours(7); // Convert to DB format (WIB as UTC)

                Console.WriteLine($"📊 Cutoff Real UTC: {cutoffTimeRealUTC:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"📊 Cutoff for DB: {cutoffTimeForDB:yyyy-MM-dd HH:mm:ss} (WIB format)");

                // ✅ KEMBALIKAN KE QUERY ASLI yang bekerja 24 jam
                var expiredTransactions = await _context.BorrowTransactions
                    .Include(bt => bt.Book)
                    .Include(bt => bt.User)
                    .Where(bt => bt.Status == "Pending" && bt.BorrowDate < cutoffTimeForDB)
                    .ToListAsync();

                if (!expiredTransactions.Any())
                {
                    Console.WriteLine($"✅ No transactions found older than {hourLimit} hours");
                    return 0;
                }

                Console.WriteLine($"⚠️ Found {expiredTransactions.Count} transactions to cancel:");

                // Batch update all expired transactions
                foreach (var transaction in expiredTransactions)
                {
                    var borrowDateFromDB = transaction.BorrowDate;
                    var borrowDateRealUTC = ConvertDBTimeToRealUTC(borrowDateFromDB);
                    var hoursOld = (currentUTC - borrowDateRealUTC).TotalHours;

                    Console.WriteLine($"  - Transaction #{transaction.TransactionId}: '{transaction.Book?.Title}' by {transaction.User?.Username} (Age: {hoursOld:F1}h)");

                    transaction.Status = "Cancelled";
                    transaction.ReturnDate = currentWIB;

                    // ✅ HANYA YANG INI DIUBAH: Format notes yang lebih baik
                    // SEBELUM: transaction.Notes = $"Auto-cancelled after {hourLimit} hour(s) timeout. Cancelled at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB";
                    // SESUDAH: Append format
                    var autoCancel = $"\n\n[AUTO-CANCELLED at {currentWIB:yyyy-MM-dd HH:mm:ss} WIB]";
                    autoCancel += $"\nReason: Request timeout after {hourLimit} hour(s)";
                    autoCancel += $"\nAge: {hoursOld:F1} hours";
                    transaction.Notes = (transaction.Notes ?? "") + autoCancel;

                    // ✅ KEMBALIKAN KE LOGIC ASLI untuk stock
                    if (transaction.Book != null)
                    {
                        transaction.Book.Quantity += 1;
                        Console.WriteLine($"📚 Restored book quantity for '{transaction.Book.Title}' (New qty: {transaction.Book.Quantity})");
                    }
                }

                // Single database save
                await _context.SaveChangesAsync();

                Console.WriteLine($"🎯 Successfully auto-cancelled {expiredTransactions.Count} transactions older than {hourLimit} hours");
                Console.WriteLine($"📅 Cancelled at UTC: {currentUTC:yyyy-MM-dd HH:mm:ss}");
                Console.WriteLine($"📅 Cancelled at WIB: {currentWIB:yyyy-MM-dd HH:mm:ss}");

                return expiredTransactions.Count;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error in auto-cancel (hours): {ex.Message}");
                throw;
            }
        }
    }
}