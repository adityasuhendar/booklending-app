using BookLendingApp.Models;
using BookLendingApp.ViewModels;

namespace BookLendingApp.Services
{
    public interface IReportService
    {
        Task<byte[]> GeneratePDFReport(AdminReportViewModel model);
        Task<byte[]> GenerateExcelReport(AdminReportViewModel model);

        // Method untuk All Transactions
        Task<byte[]> GenerateTransactionsPDF(List<BorrowTransaction> transactions, string status, string search);
        Task<byte[]> GenerateTransactionsExcel(List<BorrowTransaction> transactions, string status, string search);

        // Tambahkan method baru untuk User Management
        Task<byte[]> GenerateUsersPDF(List<ReportUserStatistic> users, string statusFilter, string loanFilter, string search);
        Task<byte[]> GenerateUsersExcel(List<ReportUserStatistic> users, string statusFilter, string loanFilter, string search);
    }
}