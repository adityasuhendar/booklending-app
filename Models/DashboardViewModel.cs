using BookLendingApp.Models;
using System;
using System.Collections.Generic;

namespace BookLendingApp.ViewModels
{
    public class DashboardViewModel
    {
        public int TotalBooks { get; set; }
        public int TotalBorrowed { get; set; }
        public int PendingRequests { get; set; }
        public int OverdueBooks { get; set; }

        public List<string> ActivityDates { get; set; }
        public List<int> BorrowedCounts { get; set; }
        public List<int> ReturnedCounts { get; set; }

        public List<CategoryData> PopularCategories { get; set; }

        public List<BorrowTransaction> RecentTransactions { get; set; }
        public List<BorrowTransaction> PendingApprovals { get; set; }

        public class CategoryData
        {
            public string CategoryName { get; set; }
            public int BookCount { get; set; }
        }
    }
}