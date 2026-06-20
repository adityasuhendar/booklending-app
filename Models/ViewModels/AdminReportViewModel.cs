using BookLendingApp.Models;

namespace BookLendingApp.ViewModels
{
    public class AdminReportViewModel
    {
        public DateTime StartDate { get; set; } = DateTime.UtcNow.AddMonths(-1);
        public DateTime EndDate { get; set; } = DateTime.UtcNow.AddDays(1);
        public string ReportType { get; set; } = "All";
        public string Status { get; set; } = "All";
        public string CategoryFilter { get; set; } = "All";
        public string SearchTerm { get; set; } = "";
        public List<Category> Categories { get; set; } = new();

        // Pagination properties
        public int CurrentPage { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalItems { get; set; }
        public int TotalPages => (int)Math.Ceiling((double)TotalItems / PageSize);

        // Statistics
        public int TotalTransactions { get; set; }
        public int PendingCount { get; set; }
        public int BorrowedCount { get; set; }
        public int ReturnedCount { get; set; }
        public int CancelledCount { get; set; }
        public int OverdueCount { get; set; }

        // 🆕 ADDED: Missing properties for Excel report
        public int TotalBooks { get; set; }
        public int TotalUsers { get; set; }
        public int ActiveBooks { get; set; }
        public int AvailableBooks { get; set; }

        // Data
        public List<BorrowTransaction> Transactions { get; set; } = new();
        public List<ReportBookStatistic> BookStatistics { get; set; } = new();
        public List<ReportUserStatistic> UserStatistics { get; set; } = new();

        // 🆕 ADDED: Alias for compatibility with ReportService
        public List<BorrowTransaction> RecentTransactions => Transactions;

        // Charts data
        public List<DailyTransactionData> DailyTrendData { get; set; } = new();

        // 🆕 ADDED: Additional metrics for Excel report
        public double AverageTransactionsPerDay { get; set; }
        public double ReturnRate { get; set; }
        public double OverdueRate { get; set; }
        public double SystemEfficiency { get; set; }

        // 🆕 ADDED: Report metadata
        public DateTime GeneratedAt { get; set; } = DateTime.UtcNow.AddHours(7); // WIB
        public string GeneratedBy { get; set; } = "Admin System";
        public string TimeZone { get; set; } = "WIB (UTC+7)";

        // 🆕 ADDED: Convert existing data to new format for Excel compatibility
        public List<UserStatistic> TopUsers => UserStatistics?.Select(u => new UserStatistic
        {
            Username = u.Username,
            FullName = u.Email,
            TotalTransactions = u.TotalBorrows,
            ActiveBorrows = u.CurrentlyBorrowed,
            CompletedReturns = u.TotalBorrows - u.CurrentlyBorrowed,
            CancelledRequests = 0, // Calculate if needed
            OverdueItems = u.OverdueBooks,
            LastActivity = u.LastActivity
        }).ToList() ?? new List<UserStatistic>();

        public List<BookStatistic> PopularBooks => BookStatistics?.Select(b => new BookStatistic
        {
            Title = b.Title,
            Author = b.Author,
            ISBN = "N/A",
            TotalBorrows = b.TotalBorrows,
            CurrentlyBorrowed = b.CurrentlyBorrowed,
            AvailableQuantity = 0, // Calculate if needed
            TotalQuantity = 0,
            LastBorrowed = DateTime.UtcNow,
            PopularityScore = b.TotalBorrows * 1.0
        }).ToList() ?? new List<BookStatistic>();
    }

    // Chart data class
    public class DailyTransactionData
    {
        public DateTime Date { get; set; }
        public int TransactionCount { get; set; }
        public string DateLabel { get; set; } = "";
    }

    // Book statistics
    public class ReportBookStatistic
    {
        public int BookId { get; set; }
        public string Title { get; set; } = "";
        public string Author { get; set; } = "";
        public int TotalBorrows { get; set; }
        public int CurrentlyBorrowed { get; set; }
        public int TotalReturned { get; set; }
        public string Categories { get; set; } = "";
    }

    // User statistics
    public class ReportUserStatistic
    {
        public int UserId { get; set; }
        public string Username { get; set; } = "";
        public string Email { get; set; } = "";
        public int TotalBorrows { get; set; }
        public int CurrentlyBorrowed { get; set; }
        public int OverdueBooks { get; set; }
        public DateTime LastActivity { get; set; }
    }

    // 🆕 ADDED: Helper classes for Excel compatibility
    public class UserStatistic
    {
        public string Username { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public int TotalTransactions { get; set; }
        public int ActiveBorrows { get; set; }
        public int CompletedReturns { get; set; }
        public int CancelledRequests { get; set; }
        public int OverdueItems { get; set; }
        public DateTime LastActivity { get; set; }
    }

    public class BookStatistic
    {
        public string Title { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public string ISBN { get; set; } = string.Empty;
        public int TotalBorrows { get; set; }
        public int CurrentlyBorrowed { get; set; }
        public int AvailableQuantity { get; set; }
        public int TotalQuantity { get; set; }
        public DateTime LastBorrowed { get; set; }
        public double PopularityScore { get; set; }
    }
}