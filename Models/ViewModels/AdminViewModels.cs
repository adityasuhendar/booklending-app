using BookLendingApp.Models;
namespace BookLendingApp.ViewModels
{
    public class AdminDashboardViewModel
    {
        public int PendingRequestsCount { get; set; }
        public int ActiveLoansCount { get; set; }
        public int OverdueBooksCount { get; set; }
        public int TotalBooksCount { get; set; }
        public int AvailableBooksCount { get; set; }
        public int TotalUsersCount { get; set; }
    }

    public class AllTransactionsViewModel
    {
        public List<BorrowTransaction> Transactions { get; set; } = new();
        public int CurrentPage { get; set; } = 1;
        public int PageSize { get; set; } = 10;
        public int TotalPages { get; set; }
        public int TotalItems { get; set; }
        public string CurrentStatus { get; set; } = "All";
        public string SearchTerm { get; set; } = "";
    }

    public class AdminUserManagementViewModel
    {
        public int UserId { get; set; }
        public string Username { get; set; } = "";
        public string Email { get; set; } = "";
        public string FullName { get; set; } = "";
        public bool IsActive { get; set; }
        public int ActiveLoansCount { get; set; }
        public int OverdueLoansCount { get; set; }
        public DateTime CreatedDate { get; set; }
        public DateTime? LastLoginDate { get; set; }
        public List<string> Roles { get; set; } = new List<string>();
        public int ActiveTransactions { get; set; }
        public int TotalTransactions { get; set; }
        public string? IdentityUserId { get; set; }
    }

    // Tambahkan ViewModel baru untuk User Management dengan pagination dan filter
    public class UserManagementViewModel
    {
        public List<AdminUserManagementViewModel> Users { get; set; } = new();
        public int CurrentPage { get; set; } = 1;
        public int PageSize { get; set; } = 20;
        public int TotalPages { get; set; }
        public int TotalItems { get; set; }

        // Filters
        public string StatusFilter { get; set; } = "All";
        public string LoanFilter { get; set; } = "All";
        public string SearchTerm { get; set; } = "";

        // Statistics
        public int TotalUsers { get; set; }
        public int ActiveUsers { get; set; }
        public int TotalActiveLoans { get; set; }
        public int TotalOverdueLoans { get; set; }
    }
}