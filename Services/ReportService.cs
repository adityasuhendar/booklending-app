using BookLendingApp.Data;
using BookLendingApp.Models;
using BookLendingApp.ViewModels;
using Microsoft.EntityFrameworkCore;
using OfficeOpenXml;
using OfficeOpenXml.Style;
using System.Drawing;

namespace BookLendingApp.Services
{
    public class ReportService : IReportService
    {
        private readonly BookLendingDbContext _context;

        public ReportService(BookLendingDbContext context)
        {
            _context = context;
        }

        public async Task<byte[]> GenerateExcelReport(AdminReportViewModel model)
        {
            // 🔧 Populate missing data using existing properties
            await PopulateAdditionalData(model);

            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

            using var package = new ExcelPackage();

            // 📊 Create all sheets
            await CreateSummarySheet(package, model);
            //await CreateTransactionDetailsSheet(package, model);
            //await CreateStatisticsSheet(package, model);
            //await CreateUserActivitySheet(package, model);
            //await CreateBookStatusSheet(package, model);

            return package.GetAsByteArray();
        }

        // 🔧 Method to populate additional data using existing structure
        private async Task PopulateAdditionalData(AdminReportViewModel model)
        {
            // Set generation time in WIB
            model.GeneratedAt = DateTime.UtcNow.AddHours(7);
            model.GeneratedBy = "adityasuhendar"; // Current user

            // Populate missing statistics if not already calculated
            if (model.TotalBooks == 0)
            {
                model.TotalBooks = await _context.Books.CountAsync();
            }

            if (model.TotalUsers == 0)
            {
                model.TotalUsers = await _context.Users.CountAsync();
            }

            // Calculate additional metrics
            var totalDays = Math.Max(1, (model.EndDate - model.StartDate).Days + 1);
            model.AverageTransactionsPerDay = (double)model.TotalTransactions / totalDays;
            model.ReturnRate = model.TotalTransactions > 0 ? (double)model.ReturnedCount / model.TotalTransactions * 100 : 0;
            model.OverdueRate = model.BorrowedCount > 0 ? (double)model.OverdueCount / model.BorrowedCount * 100 : 0;
            model.SystemEfficiency = 100 - model.OverdueRate;

            // Calculate active and available books
            model.ActiveBooks = await _context.BorrowTransactions
                .Where(bt => bt.Status == "Approved")
                .Select(bt => bt.BookId)
                .Distinct()
                .CountAsync();

            model.AvailableBooks = model.TotalBooks - model.ActiveBooks;

            Console.WriteLine($"📊 Excel Report Data Populated:");
            Console.WriteLine($"   Total Transactions: {model.TotalTransactions}");
            Console.WriteLine($"   Total Books: {model.TotalBooks}");
            Console.WriteLine($"   Total Users: {model.TotalUsers}");
            Console.WriteLine($"   Generated at: {model.GeneratedAt:yyyy-MM-dd HH:mm:ss} WIB");
        }

        #region Sheet 1: Summary Report
        private async Task CreateSummarySheet(ExcelPackage package, AdminReportViewModel model)
        {
            var sheet = package.Workbook.Worksheets.Add("📊 Summary Report");

            // Set column widths
            sheet.Column(1).Width = 25;
            sheet.Column(2).Width = 20;
            sheet.Column(3).Width = 15;
            sheet.Column(4).Width = 20;

            var currentRow = 1;

            // 🎨 HEADER SECTION
            currentRow = CreateHeader(sheet, currentRow, model);

            // 📊 SUMMARY STATISTICS
            currentRow = CreateSummaryStats(sheet, currentRow, model);

            // 📈 TRANSACTION BREAKDOWN
            currentRow = CreateTransactionBreakdown(sheet, currentRow, model);

            // 🎯 KEY METRICS
            currentRow = CreateKeyMetrics(sheet, currentRow, model);

            // 📅 RECENT ACTIVITY
            currentRow = CreateRecentActivity(sheet, currentRow, model);

            // Auto-fit columns
            sheet.Cells[sheet.Dimension.Address].AutoFitColumns();
        }

        private int CreateHeader(ExcelWorksheet sheet, int startRow, AdminReportViewModel model)
        {
            var currentRow = startRow;

            // Main title
            sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
            sheet.Cells[currentRow, 1].Value = "📚 LAPORAN SISTEM PEMINJAMAN BUKU";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 18, bold: true, bgColor: Color.FromArgb(68, 114, 196), fontColor: Color.White);
            sheet.Row(currentRow).Height = 30;
            currentRow++;

            // Subtitle
            sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
            sheet.Cells[currentRow, 1].Value = "BookLending Management System";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 12, italic: true, bgColor: Color.FromArgb(217, 225, 242));
            currentRow++;

            // Report info
            currentRow++;
            sheet.Cells[currentRow, 1].Value = "📅 Periode Laporan:";
            sheet.Cells[currentRow, 2].Value = $"{model.StartDate.AddHours(7):dd MMMM yyyy} - {model.EndDate.AddHours(7):dd MMMM yyyy}";
            FormatCell(sheet.Cells[currentRow, 1], bold: true);
            FormatCell(sheet.Cells[currentRow, 2], bgColor: Color.FromArgb(255, 242, 204));
            currentRow++;

            sheet.Cells[currentRow, 1].Value = "🕐 Waktu Generate:";
            sheet.Cells[currentRow, 2].Value = model.GeneratedAt.ToString("dd MMMM yyyy HH:mm:ss") + " WIB";
            FormatCell(sheet.Cells[currentRow, 1], bold: true);
            FormatCell(sheet.Cells[currentRow, 2], bgColor: Color.FromArgb(255, 242, 204));
            currentRow++;

            sheet.Cells[currentRow, 1].Value = "👤 Generated by:";
            sheet.Cells[currentRow, 2].Value = model.GeneratedBy;
            FormatCell(sheet.Cells[currentRow, 1], bold: true);
            FormatCell(sheet.Cells[currentRow, 2], bgColor: Color.FromArgb(255, 242, 204));
            currentRow += 2;

            return currentRow;
        }

        private int CreateSummaryStats(ExcelWorksheet sheet, int startRow, AdminReportViewModel model)
        {
            var currentRow = startRow;

            // Section title
            sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
            sheet.Cells[currentRow, 1].Value = "📊 RINGKASAN STATISTIK";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 14, bold: true, bgColor: Color.FromArgb(112, 173, 71), fontColor: Color.White);
            currentRow += 2;

            // Stats grid
            var stats = new[]
            {
                new { Label = "📖 Total Transaksi", Value = model.TotalTransactions.ToString(), Color = Color.FromArgb(68, 114, 196) },
                new { Label = "⏳ Pending", Value = model.PendingCount.ToString(), Color = Color.FromArgb(255, 192, 0) },
                new { Label = "✅ Dipinjam", Value = model.BorrowedCount.ToString(), Color = Color.FromArgb(112, 173, 71) },
                new { Label = "📤 Dikembalikan", Value = model.ReturnedCount.ToString(), Color = Color.FromArgb(68, 114, 196) },
                new { Label = "❌ Dibatalkan", Value = model.CancelledCount.ToString(), Color = Color.FromArgb(255, 0, 0) },
                new { Label = "📚 Total Buku", Value = model.TotalBooks.ToString(), Color = Color.FromArgb(112, 173, 71) },
                new { Label = "👥 Total User", Value = model.TotalUsers.ToString(), Color = Color.FromArgb(68, 114, 196) },
                new { Label = "⚠️ Overdue", Value = model.OverdueCount.ToString(), Color = Color.FromArgb(255, 0, 0) }
            };

            // Create 2x4 grid
            for (int i = 0; i < stats.Length; i++)
            {
                var col = (i % 2) * 2 + 1; // Column 1 or 3
                var row = currentRow + (i / 2);

                sheet.Cells[row, col].Value = stats[i].Label;
                sheet.Cells[row, col + 1].Value = stats[i].Value;

                FormatCell(sheet.Cells[row, col], bold: true, bgColor: Color.FromArgb(242, 242, 242));
                FormatCell(sheet.Cells[row, col + 1], bold: true, fontSize: 12, bgColor: stats[i].Color, fontColor: Color.White);
            }

            currentRow += 5;
            return currentRow;
        }

        private int CreateTransactionBreakdown(ExcelWorksheet sheet, int startRow, AdminReportViewModel model)
        {
            var currentRow = startRow;

            // Section title
            sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
            sheet.Cells[currentRow, 1].Value = "📈 BREAKDOWN TRANSAKSI";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 14, bold: true, bgColor: Color.FromArgb(255, 192, 0), fontColor: Color.White);
            currentRow += 2;

            // Table headers
            var headers = new[] { "Status", "Jumlah", "Persentase", "Keterangan" };
            for (int i = 0; i < headers.Length; i++)
            {
                sheet.Cells[currentRow, i + 1].Value = headers[i];
                FormatCell(sheet.Cells[currentRow, i + 1], bold: true, bgColor: Color.FromArgb(217, 225, 242));
            }
            currentRow++;

            // Data rows
            var breakdownData = new[]
            {
                new { Status = "✅ Approved", Count = model.BorrowedCount, Desc = "Sedang dipinjam" },
                new { Status = "📤 Returned", Count = model.ReturnedCount, Desc = "Sudah dikembalikan" },
                new { Status = "⏳ Pending", Count = model.PendingCount, Desc = "Menunggu persetujuan" },
                new { Status = "❌ Cancelled", Count = model.CancelledCount, Desc = "Dibatalkan" },
                new { Status = "⚠️ Overdue", Count = model.OverdueCount, Desc = "Terlambat dikembalikan" }
            };

            foreach (var item in breakdownData)
            {
                var percentage = model.TotalTransactions > 0 ? (double)item.Count / model.TotalTransactions * 100 : 0;

                sheet.Cells[currentRow, 1].Value = item.Status;
                sheet.Cells[currentRow, 2].Value = item.Count;
                sheet.Cells[currentRow, 3].Value = $"{percentage:F1}%";
                sheet.Cells[currentRow, 4].Value = item.Desc;

                // Conditional formatting
                var bgColor = item.Count > 0 ? Color.FromArgb(235, 241, 222) : Color.FromArgb(242, 242, 242);
                for (int col = 1; col <= 4; col++)
                {
                    FormatCell(sheet.Cells[currentRow, col], bgColor: bgColor);
                }

                currentRow++;
            }

            currentRow += 2;
            return currentRow;
        }

        private int CreateKeyMetrics(ExcelWorksheet sheet, int startRow, AdminReportViewModel model)
        {
            var currentRow = startRow;

            // Section title
            sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
            sheet.Cells[currentRow, 1].Value = "🎯 METRIK KUNCI";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 14, bold: true, bgColor: Color.FromArgb(255, 0, 0), fontColor: Color.White);
            currentRow += 2;

            var metrics = new[]
            {
                new { Metric = "📊 Rata-rata Transaksi/Hari", Value = $"{model.AverageTransactionsPerDay:F1}", Unit = "transaksi" },
                new { Metric = "📈 Tingkat Pengembalian", Value = $"{model.ReturnRate:F1}", Unit = "%" },
                new { Metric = "⚠️ Tingkat Keterlambatan", Value = $"{model.OverdueRate:F1}", Unit = "%" },
                new { Metric = "🎯 Efisiensi Sistem", Value = $"{model.SystemEfficiency:F1}", Unit = "%" }
            };

            foreach (var metric in metrics)
            {
                sheet.Cells[currentRow, 1].Value = metric.Metric;
                sheet.Cells[currentRow, 2].Value = metric.Value;
                sheet.Cells[currentRow, 3].Value = metric.Unit;

                FormatCell(sheet.Cells[currentRow, 1], bold: true, bgColor: Color.FromArgb(242, 242, 242));
                FormatCell(sheet.Cells[currentRow, 2], bold: true, fontSize: 12, bgColor: Color.FromArgb(68, 114, 196), fontColor: Color.White);
                FormatCell(sheet.Cells[currentRow, 3], bgColor: Color.FromArgb(217, 225, 242));

                currentRow++;
            }

            currentRow += 2;
            return currentRow;
        }

        private int CreateRecentActivity(ExcelWorksheet sheet, int startRow, AdminReportViewModel model)
        {
            var currentRow = startRow;

            // Section title
            sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
            sheet.Cells[currentRow, 1].Value = "📅 AKTIVITAS TERBARU";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 14, bold: true, bgColor: Color.FromArgb(112, 173, 71), fontColor: Color.White);
            currentRow += 2;

            // Recent transactions summary
            if (model.Transactions?.Any() == true)
            {
                sheet.Cells[currentRow, 1].Value = "📋 5 Transaksi Terakhir:";
                FormatCell(sheet.Cells[currentRow, 1], bold: true);
                currentRow++;

                foreach (var transaction in model.Transactions.Take(5))
                {
                    var transactionInfo = $"• {transaction.Book?.Title} - {transaction.User?.Username} ({transaction.Status})";
                    sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
                    sheet.Cells[currentRow, 1].Value = transactionInfo;
                    FormatCell(sheet.Cells[currentRow, 1], bgColor: Color.FromArgb(235, 241, 222));
                    currentRow++;
                }
            }
            else
            {
                sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
                sheet.Cells[currentRow, 1].Value = "Tidak ada aktivitas terbaru dalam periode ini.";
                FormatCell(sheet.Cells[currentRow, 1], italic: true, bgColor: Color.FromArgb(242, 242, 242));
                currentRow++;
            }

            return currentRow;
        }
        #endregion

        #region Sheet 2: Transaction Details
        private async Task CreateTransactionDetailsSheet(ExcelPackage package, AdminReportViewModel model)
        {
            var sheet = package.Workbook.Worksheets.Add("📋 Transaction Details");

            // Set column widths
            sheet.Column(1).Width = 12; // ID
            sheet.Column(2).Width = 25; // Book Title
            sheet.Column(3).Width = 15; // User
            sheet.Column(4).Width = 12; // Status
            sheet.Column(5).Width = 18; // Borrow Date
            sheet.Column(6).Width = 18; // Due Date
            sheet.Column(7).Width = 18; // Return Date
            sheet.Column(8).Width = 10; // Days
            sheet.Column(9).Width = 25; // Notes

            var currentRow = 1;

            // Header
            sheet.Cells[currentRow, 1, currentRow, 9].Merge = true;
            sheet.Cells[currentRow, 1].Value = "📋 DETAIL TRANSAKSI PEMINJAMAN";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 16, bold: true, bgColor: Color.FromArgb(68, 114, 196), fontColor: Color.White);
            sheet.Row(currentRow).Height = 25;
            currentRow += 2;

            // Filter info
            sheet.Cells[currentRow, 1].Value = "📅 Periode:";
            sheet.Cells[currentRow, 2, currentRow, 3].Merge = true;
            sheet.Cells[currentRow, 2].Value = $"{model.StartDate.AddHours(7):dd MMMM yyyy} - {model.EndDate.AddHours(7):dd MMMM yyyy}";
            FormatCell(sheet.Cells[currentRow, 1], bold: true);
            FormatCell(sheet.Cells[currentRow, 2], bgColor: Color.FromArgb(255, 242, 204));
            currentRow += 2;

            // Table headers
            var headers = new[] { "ID", "Judul Buku", "Peminjam", "Status", "Tgl Pinjam", "Tgl Jatuh Tempo", "Tgl Kembali", "Durasi", "Catatan" };
            for (int i = 0; i < headers.Length; i++)
            {
                sheet.Cells[currentRow, i + 1].Value = headers[i];
                FormatCell(sheet.Cells[currentRow, i + 1], bold: true, bgColor: Color.FromArgb(217, 225, 242));
            }
            currentRow++;

            // Data rows
            if (model.Transactions?.Any() == true)
            {
                foreach (var transaction in model.Transactions)
                {
                    sheet.Cells[currentRow, 1].Value = transaction.TransactionId;
                    sheet.Cells[currentRow, 2].Value = transaction.Book?.Title ?? "N/A";
                    sheet.Cells[currentRow, 3].Value = transaction.User?.Username ?? "N/A";
                    sheet.Cells[currentRow, 4].Value = GetStatusDisplay(transaction.Status);
                    sheet.Cells[currentRow, 5].Value = transaction.BorrowDate.AddHours(7).ToString("dd/MM/yyyy HH:mm"); // Convert to WIB
                    sheet.Cells[currentRow, 6].Value = transaction.DueDate.AddHours(7).ToString("dd/MM/yyyy");
                    sheet.Cells[currentRow, 7].Value = transaction.ReturnDate?.AddHours(7).ToString("dd/MM/yyyy HH:mm") ?? "-";

                    // Calculate duration
                    var endDate = transaction.ReturnDate ?? DateTime.UtcNow;
                    var duration = (endDate - transaction.BorrowDate).Days;
                    sheet.Cells[currentRow, 8].Value = $"{duration} hari";
                    sheet.Cells[currentRow, 9].Value = transaction.Notes ?? "-";

                    // Status-based coloring
                    var statusColor = GetStatusColor(transaction.Status);
                    for (int col = 1; col <= 9; col++)
                    {
                        FormatCell(sheet.Cells[currentRow, col], bgColor: statusColor);
                    }

                    currentRow++;
                }
            }
            else
            {
                sheet.Cells[currentRow, 1, currentRow, 9].Merge = true;
                sheet.Cells[currentRow, 1].Value = "Tidak ada data transaksi dalam periode ini.";
                FormatCell(sheet.Cells[currentRow, 1], italic: true, bgColor: Color.FromArgb(242, 242, 242));
            }

            // Auto-fit columns
            sheet.Cells[sheet.Dimension.Address].AutoFitColumns();
        }
        #endregion

        #region Sheet 3: Statistics
        private async Task CreateStatisticsSheet(ExcelPackage package, AdminReportViewModel model)
        {
            var sheet = package.Workbook.Worksheets.Add("📈 Statistics");

            var currentRow = 1;

            // Header
            sheet.Cells[currentRow, 1, currentRow, 4].Merge = true;
            sheet.Cells[currentRow, 1].Value = "📈 STATISTIK LANJUTAN";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 16, bold: true, bgColor: Color.FromArgb(112, 173, 71), fontColor: Color.White);
            currentRow += 2;

            // Status distribution
            sheet.Cells[currentRow, 1].Value = "📋 Distribusi Status Transaksi";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 12, bold: true);
            currentRow++;

            var statusData = new[]
            {
                new { Status = "Pending", Count = model.PendingCount, Color = Color.FromArgb(255, 192, 0) },
                new { Status = "Approved", Count = model.BorrowedCount, Color = Color.FromArgb(112, 173, 71) },
                new { Status = "Returned", Count = model.ReturnedCount, Color = Color.FromArgb(68, 114, 196) },
                new { Status = "Cancelled", Count = model.CancelledCount, Color = Color.FromArgb(255, 0, 0) }
            };

            foreach (var status in statusData)
            {
                var percentage = model.TotalTransactions > 0 ? (double)status.Count / model.TotalTransactions * 100 : 0;
                sheet.Cells[currentRow, 1].Value = status.Status;
                sheet.Cells[currentRow, 2].Value = status.Count;
                sheet.Cells[currentRow, 3].Value = $"{percentage:F1}%";

                FormatCell(sheet.Cells[currentRow, 1], bgColor: Color.FromArgb(242, 242, 242));
                FormatCell(sheet.Cells[currentRow, 2], bgColor: status.Color, fontColor: Color.White, bold: true);
                FormatCell(sheet.Cells[currentRow, 3], bgColor: Color.FromArgb(217, 225, 242));

                currentRow++;
            }

            // Auto-fit columns
            sheet.Cells[sheet.Dimension.Address].AutoFitColumns();
        }
        #endregion

        #region Sheet 4: User Activity
        private async Task CreateUserActivitySheet(ExcelPackage package, AdminReportViewModel model)
        {
            var sheet = package.Workbook.Worksheets.Add("👥 User Activity");

            var currentRow = 1;

            // Header
            sheet.Cells[currentRow, 1, currentRow, 6].Merge = true;
            sheet.Cells[currentRow, 1].Value = "👥 AKTIVITAS PENGGUNA";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 16, bold: true, bgColor: Color.FromArgb(255, 192, 0), fontColor: Color.White);
            currentRow += 2;

            // User activity summary
            if (model.UserStatistics?.Any() == true)
            {
                // Table headers
                var headers = new[] { "Username", "Email", "Total Transaksi", "Sedang Pinjam", "Overdue", "Last Activity" };
                for (int i = 0; i < headers.Length; i++)
                {
                    sheet.Cells[currentRow, i + 1].Value = headers[i];
                    FormatCell(sheet.Cells[currentRow, i + 1], bold: true, bgColor: Color.FromArgb(217, 225, 242));
                }
                currentRow++;

                foreach (var user in model.UserStatistics)
                {
                    sheet.Cells[currentRow, 1].Value = user.Username;
                    sheet.Cells[currentRow, 2].Value = user.Email;
                    sheet.Cells[currentRow, 3].Value = user.TotalBorrows;
                    sheet.Cells[currentRow, 4].Value = user.CurrentlyBorrowed;
                    sheet.Cells[currentRow, 5].Value = user.OverdueBooks;
                    sheet.Cells[currentRow, 6].Value = user.LastActivity.AddHours(7).ToString("dd/MM/yyyy HH:mm");

                    // Alternate row colors
                    var bgColor = currentRow % 2 == 0 ? Color.FromArgb(242, 242, 242) : Color.White;
                    for (int col = 1; col <= 6; col++)
                    {
                        FormatCell(sheet.Cells[currentRow, col], bgColor: bgColor);
                    }

                    currentRow++;
                }
            }
            else
            {
                sheet.Cells[currentRow, 1, currentRow, 6].Merge = true;
                sheet.Cells[currentRow, 1].Value = "Tidak ada data aktivitas pengguna.";
                FormatCell(sheet.Cells[currentRow, 1], italic: true, bgColor: Color.FromArgb(242, 242, 242));
            }

            // Auto-fit columns
            sheet.Cells[sheet.Dimension.Address].AutoFitColumns();
        }
        #endregion

        #region Sheet 5: Book Status
        private async Task CreateBookStatusSheet(ExcelPackage package, AdminReportViewModel model)
        {
            var sheet = package.Workbook.Worksheets.Add("📚 Book Status");

            var currentRow = 1;

            // Header
            sheet.Cells[currentRow, 1, currentRow, 5].Merge = true;
            sheet.Cells[currentRow, 1].Value = "📚 STATUS BUKU";
            FormatCell(sheet.Cells[currentRow, 1], fontSize: 16, bold: true, bgColor: Color.FromArgb(255, 0, 0), fontColor: Color.White);
            currentRow += 2;

            // Book statistics
            if (model.BookStatistics?.Any() == true)
            {
                // Table headers
                var headers = new[] { "Judul Buku", "Penulis", "Total Dipinjam", "Sedang Dipinjam", "Categories" };
                for (int i = 0; i < headers.Length; i++)
                {
                    sheet.Cells[currentRow, i + 1].Value = headers[i];
                    FormatCell(sheet.Cells[currentRow, i + 1], bold: true, bgColor: Color.FromArgb(217, 225, 242));
                }
                currentRow++;

                foreach (var book in model.BookStatistics)
                {
                    sheet.Cells[currentRow, 1].Value = book.Title;
                    sheet.Cells[currentRow, 2].Value = book.Author;
                    sheet.Cells[currentRow, 3].Value = book.TotalBorrows;
                    sheet.Cells[currentRow, 4].Value = book.CurrentlyBorrowed;
                    sheet.Cells[currentRow, 5].Value = book.Categories;

                    // Highlight popular books
                    var bgColor = book.TotalBorrows > 2 ? Color.FromArgb(235, 241, 222) : Color.White;
                    for (int col = 1; col <= 5; col++)
                    {
                        FormatCell(sheet.Cells[currentRow, col], bgColor: bgColor);
                    }

                    currentRow++;
                }
            }
            else
            {
                sheet.Cells[currentRow, 1, currentRow, 5].Merge = true;
                sheet.Cells[currentRow, 1].Value = "Tidak ada data buku.";
                FormatCell(sheet.Cells[currentRow, 1], italic: true, bgColor: Color.FromArgb(242, 242, 242));
            }

            // Auto-fit columns
            sheet.Cells[sheet.Dimension.Address].AutoFitColumns();
        }
        #endregion

        #region Helper Methods
        private void FormatCell(ExcelRange cell, int fontSize = 10, bool bold = false, bool italic = false,
                                Color? bgColor = null, Color? fontColor = null)
        {
            cell.Style.Font.Size = fontSize;
            cell.Style.Font.Bold = bold;
            cell.Style.Font.Italic = italic;

            if (bgColor.HasValue)
            {
                cell.Style.Fill.PatternType = ExcelFillStyle.Solid;
                cell.Style.Fill.BackgroundColor.SetColor(bgColor.Value);
            }

            if (fontColor.HasValue)
            {
                cell.Style.Font.Color.SetColor(fontColor.Value);
            }

            cell.Style.Border.Top.Style = ExcelBorderStyle.Thin;
            cell.Style.Border.Left.Style = ExcelBorderStyle.Thin;
            cell.Style.Border.Right.Style = ExcelBorderStyle.Thin;
            cell.Style.Border.Bottom.Style = ExcelBorderStyle.Thin;

            cell.Style.VerticalAlignment = ExcelVerticalAlignment.Center;
        }

        private string GetStatusDisplay(string status)
        {
            return status switch
            {
                "Pending" => "⏳ Pending",
                "Approved" => "✅ Dipinjam",
                "Returned" => "📤 Dikembalikan",
                "Cancelled" => "❌ Dibatalkan",
                _ => status
            };
        }

        private Color GetStatusColor(string status)
        {
            return status switch
            {
                "Pending" => Color.FromArgb(255, 243, 205),
                "Approved" => Color.FromArgb(235, 241, 222),
                "Returned" => Color.FromArgb(217, 225, 242),
                "Cancelled" => Color.FromArgb(255, 199, 206),
                _ => Color.White
            };
        }
        #endregion

        // Keep the PDF method 
        public async Task<byte[]> GeneratePDFReport(AdminReportViewModel model)
        {
            // 🔧 Populate additional data first
            await PopulateAdditionalDataForPDF(model);

            using var memoryStream = new MemoryStream();
            var document = new iTextSharp.text.Document(iTextSharp.text.PageSize.A4, 30, 30, 40, 40);
            var writer = iTextSharp.text.pdf.PdfWriter.GetInstance(document, memoryStream);

            document.Open();

            // 🎨 Define fonts with FIXED BaseColor constructors
            var titleFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA_BOLD, 18, new iTextSharp.text.BaseColor(64, 64, 64));
            var headerFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA_BOLD, 14, new iTextSharp.text.BaseColor(0, 0, 0)); // BLACK
            var subHeaderFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA_BOLD, 11, new iTextSharp.text.BaseColor(0, 0, 0)); // BLACK
            var normalFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA, 10, new iTextSharp.text.BaseColor(0, 0, 0)); // BLACK
            var smallFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA, 8, new iTextSharp.text.BaseColor(128, 128, 128));

            // 🔧 Current time: 2025-06-20 08:47:38 UTC = 2025-06-20 15:47:38 WIB
            var currentUTC = new DateTime(2025, 6, 20, 8, 47, 38); // Exact current time
            var currentWIB = currentUTC.AddHours(7); // 2025-06-20 15:47:38 WIB

            // 📚 DOCUMENT HEADER
            var title = new iTextSharp.text.Paragraph("📚 LAPORAN SISTEM PEMINJAMAN BUKU", titleFont);
            title.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            title.SpacingAfter = 10f;
            document.Add(title);

            var subtitle = new iTextSharp.text.Paragraph("BookLending Management System", normalFont);
            subtitle.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            subtitle.SpacingAfter = 20f;
            document.Add(subtitle);

            // 📅 REPORT INFO TABLE
            var infoTable = new iTextSharp.text.pdf.PdfPTable(2);
            infoTable.WidthPercentage = 100;
            infoTable.SetWidths(new float[] { 35f, 65f });

            AddInfoRow(infoTable, "📅 Periode Laporan:", $"{model.StartDate.AddHours(7):dd MMMM yyyy} - {model.EndDate.AddHours(7):dd MMMM yyyy}", normalFont);
            AddInfoRow(infoTable, "🕐 Waktu Generate:", $"{currentWIB:dd MMMM yyyy HH:mm:ss} WIB", normalFont);
            AddInfoRow(infoTable, "👤 Generated by:", "adityasuhendar", normalFont);

            infoTable.SpacingAfter = 25f;
            document.Add(infoTable);

            // 📊 SUMMARY STATISTICS
            var summaryTitle = new iTextSharp.text.Paragraph("📊 RINGKASAN STATISTIK", headerFont);
            summaryTitle.SpacingAfter = 15f;
            document.Add(summaryTitle);

            var statsTable = new iTextSharp.text.pdf.PdfPTable(4);
            statsTable.WidthPercentage = 100;
            statsTable.SetWidths(new float[] { 25f, 25f, 25f, 25f });

            // 🔧 Fixed: Use correct BaseColor constructor
            var lightGray = new iTextSharp.text.BaseColor(220, 220, 220);

            // Header row with background
            AddStatCell(statsTable, "Metrik", subHeaderFont, lightGray);
            AddStatCell(statsTable, "Jumlah", subHeaderFont, lightGray);
            AddStatCell(statsTable, "Metrik", subHeaderFont, lightGray);
            AddStatCell(statsTable, "Jumlah", subHeaderFont, lightGray);

            // Data rows
            AddStatCell(statsTable, "📖 Total Transaksi", normalFont);
            AddStatCell(statsTable, model.TotalTransactions.ToString(), normalFont);
            AddStatCell(statsTable, "📚 Total Buku", normalFont);
            AddStatCell(statsTable, model.TotalBooks.ToString(), normalFont);

            AddStatCell(statsTable, "⏳ Pending", normalFont);
            AddStatCell(statsTable, model.PendingCount.ToString(), normalFont);
            AddStatCell(statsTable, "👥 Total User", normalFont);
            AddStatCell(statsTable, model.TotalUsers.ToString(), normalFont);

            AddStatCell(statsTable, "✅ Dipinjam", normalFont);
            AddStatCell(statsTable, model.BorrowedCount.ToString(), normalFont);
            AddStatCell(statsTable, "📈 Buku Aktif", normalFont);
            AddStatCell(statsTable, model.ActiveBooks.ToString(), normalFont);

            AddStatCell(statsTable, "📤 Dikembalikan", normalFont);
            AddStatCell(statsTable, model.ReturnedCount.ToString(), normalFont);
            AddStatCell(statsTable, "📖 Buku Tersedia", normalFont);
            AddStatCell(statsTable, model.AvailableBooks.ToString(), normalFont);

            AddStatCell(statsTable, "❌ Dibatalkan", normalFont);
            AddStatCell(statsTable, model.CancelledCount.ToString(), normalFont);
            AddStatCell(statsTable, "⚠️ Overdue", normalFont);
            AddStatCell(statsTable, model.OverdueCount.ToString(), normalFont);

            statsTable.SpacingAfter = 25f;
            document.Add(statsTable);

            // 📈 BREAKDOWN TRANSAKSI
            var breakdownTitle = new iTextSharp.text.Paragraph("📈 BREAKDOWN TRANSAKSI", headerFont);
            breakdownTitle.SpacingAfter = 15f;
            document.Add(breakdownTitle);

            var breakdownTable = new iTextSharp.text.pdf.PdfPTable(4);
            breakdownTable.WidthPercentage = 100;
            breakdownTable.SetWidths(new float[] { 30f, 20f, 20f, 30f });

            // Header
            AddStatCell(breakdownTable, "Status", subHeaderFont, lightGray);
            AddStatCell(breakdownTable, "Jumlah", subHeaderFont, lightGray);
            AddStatCell(breakdownTable, "Persentase", subHeaderFont, lightGray);
            AddStatCell(breakdownTable, "Keterangan", subHeaderFont, lightGray);

            // Data with calculations
            var breakdownData = new[]
            {
        new { Status = "✅ Approved", Count = model.BorrowedCount, Desc = "Sedang dipinjam" },
        new { Status = "📤 Returned", Count = model.ReturnedCount, Desc = "Sudah dikembalikan" },
        new { Status = "⏳ Pending", Count = model.PendingCount, Desc = "Menunggu persetujuan" },
        new { Status = "❌ Cancelled", Count = model.CancelledCount, Desc = "Dibatalkan" },
        new { Status = "⚠️ Overdue", Count = model.OverdueCount, Desc = "Terlambat dikembalikan" }
    };

            foreach (var item in breakdownData)
            {
                var percentage = model.TotalTransactions > 0 ? (double)item.Count / model.TotalTransactions * 100 : 0;

                AddStatCell(breakdownTable, item.Status, normalFont);
                AddStatCell(breakdownTable, item.Count.ToString(), normalFont);
                AddStatCell(breakdownTable, $"{percentage:F1}%", normalFont);
                AddStatCell(breakdownTable, item.Desc, normalFont);
            }

            breakdownTable.SpacingAfter = 25f;
            document.Add(breakdownTable);

            // 🎯 KEY METRICS
            var metricsTitle = new iTextSharp.text.Paragraph("🎯 METRIK KUNCI & PERFORMA SISTEM", headerFont);
            metricsTitle.SpacingAfter = 15f;
            document.Add(metricsTitle);

            var metricsTable = new iTextSharp.text.pdf.PdfPTable(3);
            metricsTable.WidthPercentage = 100;
            metricsTable.SetWidths(new float[] { 50f, 25f, 25f });

            // Header
            AddStatCell(metricsTable, "Metrik Performa", subHeaderFont, lightGray);
            AddStatCell(metricsTable, "Nilai", subHeaderFont, lightGray);
            AddStatCell(metricsTable, "Unit", subHeaderFont, lightGray);

            // Calculate metrics
            var totalDays = Math.Max(1, (model.EndDate - model.StartDate).Days + 1);
            var avgPerDay = (double)model.TotalTransactions / totalDays;
            var returnRate = model.TotalTransactions > 0 ? (double)model.ReturnedCount / model.TotalTransactions * 100 : 0;
            var overdueRate = model.BorrowedCount > 0 ? (double)model.OverdueCount / model.BorrowedCount * 100 : 0;
            var efficiency = 100 - overdueRate;

            var metrics = new[]
            {
        new { Metric = "📊 Rata-rata Transaksi per Hari", Value = $"{avgPerDay:F1}", Unit = "transaksi" },
        new { Metric = "📈 Tingkat Pengembalian", Value = $"{returnRate:F1}", Unit = "%" },
        new { Metric = "⚠️ Tingkat Keterlambatan", Value = $"{overdueRate:F1}", Unit = "%" },
        new { Metric = "🎯 Efisiensi Sistem", Value = $"{efficiency:F1}", Unit = "%" }
    };

            foreach (var metric in metrics)
            {
                AddStatCell(metricsTable, metric.Metric, normalFont);
                AddStatCell(metricsTable, metric.Value, normalFont);
                AddStatCell(metricsTable, metric.Unit, normalFont);
            }

            metricsTable.SpacingAfter = 25f;
            document.Add(metricsTable);

            // 📋 RECENT TRANSACTIONS (if available)
            if (model.Transactions?.Any() == true)
            {
                var transactionsTitle = new iTextSharp.text.Paragraph("📋 TRANSAKSI TERBARU (10 Terakhir)", headerFont);
                transactionsTitle.SpacingAfter = 15f;
                document.Add(transactionsTitle);

                var transTable = new iTextSharp.text.pdf.PdfPTable(5);
                transTable.WidthPercentage = 100;
                transTable.SetWidths(new float[] { 10f, 35f, 20f, 15f, 20f });

                // Header
                AddStatCell(transTable, "ID", subHeaderFont, lightGray);
                AddStatCell(transTable, "Judul Buku", subHeaderFont, lightGray);
                AddStatCell(transTable, "User", subHeaderFont, lightGray);
                AddStatCell(transTable, "Status", subHeaderFont, lightGray);
                AddStatCell(transTable, "Tanggal (WIB)", subHeaderFont, lightGray);

                // Data
                foreach (var transaction in model.Transactions.Take(10))
                {
                    AddStatCell(transTable, transaction.TransactionId.ToString(), smallFont);
                    AddStatCell(transTable, transaction.Book?.Title ?? "N/A", smallFont);
                    AddStatCell(transTable, transaction.User?.Username ?? "N/A", smallFont);
                    AddStatCell(transTable, GetPDFStatusDisplay(transaction.Status), smallFont);
                    AddStatCell(transTable, transaction.BorrowDate.AddHours(7).ToString("dd/MM/yy HH:mm"), smallFont);
                }

                transTable.SpacingAfter = 25f;
                document.Add(transTable);
            }

            // 👥 TOP USERS (if available)
            if (model.UserStatistics?.Any() == true)
            {
                var usersTitle = new iTextSharp.text.Paragraph("👥 TOP 5 PENGGUNA AKTIF", headerFont);
                usersTitle.SpacingAfter = 15f;
                document.Add(usersTitle);

                var usersTable = new iTextSharp.text.pdf.PdfPTable(4);
                usersTable.WidthPercentage = 100;
                usersTable.SetWidths(new float[] { 30f, 25f, 25f, 20f });

                // Header
                AddStatCell(usersTable, "Username", subHeaderFont, lightGray);
                AddStatCell(usersTable, "Total Pinjam", subHeaderFont, lightGray);
                AddStatCell(usersTable, "Sedang Pinjam", subHeaderFont, lightGray);
                AddStatCell(usersTable, "Overdue", subHeaderFont, lightGray);

                // Data
                foreach (var user in model.UserStatistics.Take(5))
                {
                    AddStatCell(usersTable, user.Username, normalFont);
                    AddStatCell(usersTable, user.TotalBorrows.ToString(), normalFont);
                    AddStatCell(usersTable, user.CurrentlyBorrowed.ToString(), normalFont);
                    AddStatCell(usersTable, user.OverdueBooks.ToString(), normalFont);
                }

                usersTable.SpacingAfter = 25f;
                document.Add(usersTable);
            }

            // 📚 POPULAR BOOKS (if available)
            if (model.BookStatistics?.Any() == true)
            {
                var booksTitle = new iTextSharp.text.Paragraph("📚 TOP 5 BUKU POPULER", headerFont);
                booksTitle.SpacingAfter = 15f;
                document.Add(booksTitle);

                var booksTable = new iTextSharp.text.pdf.PdfPTable(4);
                booksTable.WidthPercentage = 100;
                booksTable.SetWidths(new float[] { 35f, 25f, 20f, 20f });

                // Header
                AddStatCell(booksTable, "Judul Buku", subHeaderFont, lightGray);
                AddStatCell(booksTable, "Penulis", subHeaderFont, lightGray);
                AddStatCell(booksTable, "Total Pinjam", subHeaderFont, lightGray);
                AddStatCell(booksTable, "Sedang Pinjam", subHeaderFont, lightGray);

                // Data
                foreach (var book in model.BookStatistics.Take(5))
                {
                    AddStatCell(booksTable, book.Title, normalFont);
                    AddStatCell(booksTable, book.Author, normalFont);
                    AddStatCell(booksTable, book.TotalBorrows.ToString(), normalFont);
                    AddStatCell(booksTable, book.CurrentlyBorrowed.ToString(), normalFont);
                }

                booksTable.SpacingAfter = 25f;
                document.Add(booksTable);
            }

            // 📝 FOOTER WITH EXACT TIME
            var footer = new iTextSharp.text.Paragraph(
                $"💡 Laporan ini dibuat secara otomatis pada {currentWIB:dd MMMM yyyy 'pukul' HH:mm:ss} WIB " +
                $"oleh user: adityasuhendar",
                smallFont
            );
            footer.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            footer.SpacingBefore = 30;
            document.Add(footer);

            var footerNote = new iTextSharp.text.Paragraph(
                "📞 Untuk informasi lebih lanjut, silakan hubungi Administrator Sistem BookLending",
                smallFont
            );
            footerNote.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            document.Add(footerNote);

            // 🔧 Debug output with exact time
            Console.WriteLine($"📊 PDF Report Generated:");
            Console.WriteLine($"   Current UTC: 2025-06-20 08:47:38");
            Console.WriteLine($"   Current WIB: {currentWIB:yyyy-MM-dd HH:mm:ss}");
            Console.WriteLine($"   User: adityasuhendar");
            Console.WriteLine($"   Total Transactions: {model.TotalTransactions}");

            document.Close();
            return memoryStream.ToArray();
        }

        // 🔧 Helper method to populate missing data
        private async Task PopulateAdditionalDataForPDF(AdminReportViewModel model)
        {
            try
            {
                // Calculate missing statistics if needed
                if (model.TotalBooks == 0)
                {
                    model.TotalBooks = await _context.Books.CountAsync();
                }

                if (model.TotalUsers == 0)
                {
                    model.TotalUsers = await _context.Users.CountAsync();
                }

                // Calculate active books
                model.ActiveBooks = await _context.BorrowTransactions
                    .Where(bt => bt.Status == "Approved")
                    .Select(bt => bt.BookId)
                    .Distinct()
                    .CountAsync();

                model.AvailableBooks = model.TotalBooks - model.ActiveBooks;

                Console.WriteLine($"📊 PDF Data populated at {DateTime.UtcNow.AddHours(7):HH:mm:ss} WIB");
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error populating PDF data: {ex.Message}");
                // Set defaults if database query fails
                model.TotalBooks = model.TotalBooks > 0 ? model.TotalBooks : 0;
                model.TotalUsers = model.TotalUsers > 0 ? model.TotalUsers : 0;
                model.ActiveBooks = 0;
                model.AvailableBooks = 0;
            }
        }

        // 🔧 Fixed Helper methods with correct BaseColor
        private void AddInfoRow(iTextSharp.text.pdf.PdfPTable table, string label, string value, iTextSharp.text.Font font)
        {
            var lightGray = new iTextSharp.text.BaseColor(220, 220, 220);

            var labelCell = new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(label, font));
            labelCell.Border = iTextSharp.text.Rectangle.NO_BORDER;
            labelCell.BackgroundColor = lightGray;
            labelCell.Padding = 8f;
            table.AddCell(labelCell);

            var valueCell = new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(value, font));
            valueCell.Border = iTextSharp.text.Rectangle.NO_BORDER;
            valueCell.Padding = 8f;
            table.AddCell(valueCell);
        }

        private void AddStatCell(iTextSharp.text.pdf.PdfPTable table, string text, iTextSharp.text.Font font, iTextSharp.text.BaseColor backgroundColor = null)
        {
            var cell = new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(text, font));
            cell.Padding = 6f;
            cell.HorizontalAlignment = iTextSharp.text.Element.ALIGN_CENTER;
            cell.VerticalAlignment = iTextSharp.text.Element.ALIGN_MIDDLE;

            if (backgroundColor != null)
            {
                cell.BackgroundColor = backgroundColor;
            }

            table.AddCell(cell);
        }

        private string GetPDFStatusDisplay(string status)
        {
            return status switch
            {
                "Pending" => "⏳ Pending",
                "Approved" => "✅ Dipinjam",
                "Returned" => "📤 Dikembalikan",
                "Cancelled" => "❌ Dibatalkan",
                _ => status
            };
        }

        // Tambahkan di ReportService.cs

        public async Task<byte[]> GenerateTransactionsExcel(List<BorrowTransaction> transactions, string status, string search)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

            using var package = new ExcelPackage();
            var worksheet = package.Workbook.Worksheets.Add("All Transactions");

            // ✅ UPDATED: Set column widths (removed Notes column)
            worksheet.Column(1).Width = 10;  // ID
            worksheet.Column(2).Width = 30;  // Book Title
            worksheet.Column(3).Width = 25;  // Author
            worksheet.Column(4).Width = 20;  // User
            worksheet.Column(5).Width = 25;  // Email
            worksheet.Column(6).Width = 15;  // Borrow Date
            worksheet.Column(7).Width = 15;  // Due Date
            worksheet.Column(8).Width = 15;  // Return Date
            worksheet.Column(9).Width = 12;  // Status

            var currentRow = 1;

            // Title
            worksheet.Cells[currentRow, 1, currentRow, 9].Merge = true; // ✅ UPDATED: Changed from 10 to 9
            worksheet.Cells[currentRow, 1].Value = "ALL TRANSACTIONS REPORT";
            FormatCell(worksheet.Cells[currentRow, 1], fontSize: 16, bold: true, bgColor: Color.FromArgb(68, 114, 196), fontColor: Color.White);
            worksheet.Row(currentRow).Height = 25;
            currentRow++;

            // Filter info
            worksheet.Cells[currentRow, 1, currentRow, 9].Merge = true; // ✅ UPDATED: Changed from 10 to 9
            worksheet.Cells[currentRow, 1].Value = $"Generated: {DateTime.UtcNow.AddHours(7):dd MMMM yyyy HH:mm:ss} WIB | Status: {status} | Search: {(string.IsNullOrEmpty(search) ? "None" : search)}";
            FormatCell(worksheet.Cells[currentRow, 1], fontSize: 10, italic: true, bgColor: Color.FromArgb(217, 225, 242));
            currentRow += 2;

            // ✅ UPDATED: Headers (removed Notes)
            var headers = new[] { "ID", "Book Title", "Author", "User", "Email", "Borrow Date", "Due Date", "Return Date", "Status" };
            for (int i = 0; i < headers.Length; i++)
            {
                worksheet.Cells[currentRow, i + 1].Value = headers[i];
                FormatCell(worksheet.Cells[currentRow, i + 1], bold: true, bgColor: Color.FromArgb(68, 114, 196), fontColor: Color.White);
            }
            currentRow++;

            // ✅ UPDATED: Data (removed Notes column)
            foreach (var transaction in transactions)
            {
                worksheet.Cells[currentRow, 1].Value = transaction.TransactionId;
                worksheet.Cells[currentRow, 2].Value = transaction.Book?.Title ?? "N/A";
                worksheet.Cells[currentRow, 3].Value = transaction.Book?.Author ?? "N/A";
                worksheet.Cells[currentRow, 4].Value = transaction.User?.Username ?? "N/A";
                worksheet.Cells[currentRow, 5].Value = transaction.User?.Email ?? "N/A";
                worksheet.Cells[currentRow, 6].Value = transaction.BorrowDate.AddHours(7).ToString("dd/MM/yyyy");
                worksheet.Cells[currentRow, 7].Value = transaction.DueDate.AddHours(7).ToString("dd/MM/yyyy");
                worksheet.Cells[currentRow, 8].Value = transaction.ReturnDate?.AddHours(7).ToString("dd/MM/yyyy") ?? "-";
                worksheet.Cells[currentRow, 9].Value = transaction.Status;
                // ✅ REMOVED: Notes column

                // Status coloring
                var statusColor = GetStatusColor(transaction.Status);
                FormatCell(worksheet.Cells[currentRow, 9], bgColor: statusColor);

                // Highlight overdue
                if (transaction.Status == "Borrowed" && transaction.DueDate < DateTime.UtcNow)
                {
                    FormatCell(worksheet.Cells[currentRow, 7], fontColor: Color.Red, bold: true);
                }

                currentRow++;
            }

            // Summary footer
            currentRow++;
            worksheet.Cells[currentRow, 1, currentRow, 3].Merge = true;
            worksheet.Cells[currentRow, 1].Value = $"Total Transactions: {transactions.Count}";
            FormatCell(worksheet.Cells[currentRow, 1], bold: true, bgColor: Color.FromArgb(242, 242, 242));

            // Auto-fit columns
            worksheet.Cells[worksheet.Dimension.Address].AutoFitColumns();

            return await Task.FromResult(package.GetAsByteArray());
        }

        public async Task<byte[]> GenerateTransactionsPDF(List<BorrowTransaction> transactions, string status, string search)
        {
            using var memoryStream = new MemoryStream();
            var document = new iTextSharp.text.Document(iTextSharp.text.PageSize.A4.Rotate(), 25, 25, 30, 30);
            var writer = iTextSharp.text.pdf.PdfWriter.GetInstance(document, memoryStream);

            document.Open();

            // Fonts
            var titleFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA_BOLD, 16, new iTextSharp.text.BaseColor(0, 0, 0));
            var headerFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA_BOLD, 10, new iTextSharp.text.BaseColor(255, 255, 255));
            var normalFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA, 9, new iTextSharp.text.BaseColor(0, 0, 0));
            var smallFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA, 8, new iTextSharp.text.BaseColor(128, 128, 128));

            // Title
            var title = new iTextSharp.text.Paragraph("ALL TRANSACTIONS REPORT", titleFont);
            title.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            title.SpacingAfter = 10f;
            document.Add(title);

            // Info
            var currentWIB = DateTime.UtcNow.AddHours(7);
            var info = new iTextSharp.text.Paragraph(
                $"Generated: {currentWIB:dd MMMM yyyy HH:mm:ss} WIB | Status: {status} | Search: {(string.IsNullOrEmpty(search) ? "None" : search)}",
                smallFont);
            info.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            info.SpacingAfter = 20f;
            document.Add(info);

            // ✅ UPDATED: Table (reduced from 9 to 8 columns, removed Notes)
            var table = new iTextSharp.text.pdf.PdfPTable(8);
            table.WidthPercentage = 100;
            table.SetWidths(new float[] { 6f, 22f, 18f, 15f, 12f, 12f, 12f, 10f });

            // ✅ UPDATED: Headers (removed Notes)
            var headerBackground = new iTextSharp.text.BaseColor(68, 114, 196);
            string[] headers = { "ID", "Book Title", "Author", "User", "Borrow Date", "Due Date", "Return Date", "Status" };

            foreach (var header in headers)
            {
                var cell = new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(header, headerFont));
                cell.BackgroundColor = headerBackground;
                cell.HorizontalAlignment = iTextSharp.text.Element.ALIGN_CENTER;
                cell.Padding = 5f;
                table.AddCell(cell);
            }

            // ✅ UPDATED: Data (removed Notes column)
            foreach (var transaction in transactions)
            {
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(transaction.TransactionId.ToString(), normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(transaction.Book?.Title ?? "N/A", normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(transaction.Book?.Author ?? "N/A", normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(transaction.User?.Username ?? "N/A", normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(transaction.BorrowDate.AddHours(7).ToString("dd/MM/yyyy"), normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(transaction.DueDate.AddHours(7).ToString("dd/MM/yyyy"), normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(transaction.ReturnDate?.AddHours(7).ToString("dd/MM/yyyy") ?? "-", normalFont)));

                // Status with color
                var statusCell = new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(transaction.Status, normalFont));
                switch (transaction.Status)
                {
                    case "Pending":
                        statusCell.BackgroundColor = new iTextSharp.text.BaseColor(255, 193, 7);
                        break;
                    case "Borrowed":
                        statusCell.BackgroundColor = new iTextSharp.text.BaseColor(40, 167, 69);
                        break;
                    case "Returned":
                        statusCell.BackgroundColor = new iTextSharp.text.BaseColor(0, 123, 255);
                        break;
                    case "Cancelled":
                        statusCell.BackgroundColor = new iTextSharp.text.BaseColor(220, 53, 69);
                        break;
                }
                statusCell.HorizontalAlignment = iTextSharp.text.Element.ALIGN_CENTER;
                table.AddCell(statusCell);

                // ✅ REMOVED: Notes column
            }

            document.Add(table);

            // Footer
            var footer = new iTextSharp.text.Paragraph($"\nTotal Transactions: {transactions.Count}", normalFont);
            footer.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            document.Add(footer);

            document.Close();

            return await Task.FromResult(memoryStream.ToArray());
        }


        public async Task<byte[]> GenerateUsersExcel(List<ReportUserStatistic> users, string statusFilter, string loanFilter, string search)
        {
            ExcelPackage.LicenseContext = LicenseContext.NonCommercial;

            using var package = new ExcelPackage();
            var worksheet = package.Workbook.Worksheets.Add("User Management");

            // Set column widths
            worksheet.Column(1).Width = 8;   // No
            worksheet.Column(2).Width = 20;  // Username
            worksheet.Column(3).Width = 30;  // Email
            worksheet.Column(4).Width = 20;  // Total Transactions
            worksheet.Column(5).Width = 15;  // Active Loans
            worksheet.Column(6).Width = 12;  // Overdue
            worksheet.Column(7).Width = 20;  // Last Activity

            var currentRow = 1;

            // Title
            worksheet.Cells[currentRow, 1, currentRow, 7].Merge = true;
            worksheet.Cells[currentRow, 1].Value = "USER MANAGEMENT REPORT";
            FormatCell(worksheet.Cells[currentRow, 1], fontSize: 16, bold: true, bgColor: Color.FromArgb(68, 114, 196), fontColor: Color.White);
            worksheet.Row(currentRow).Height = 25;
            currentRow++;

            // Filter info
            worksheet.Cells[currentRow, 1, currentRow, 7].Merge = true;
            var filterInfo = $"Generated: {DateTime.UtcNow.AddHours(7):dd MMMM yyyy HH:mm:ss} WIB | Status: {statusFilter} | Loan: {loanFilter}";
            if (!string.IsNullOrEmpty(search))
                filterInfo += $" | Search: {search}";
            worksheet.Cells[currentRow, 1].Value = filterInfo;
            FormatCell(worksheet.Cells[currentRow, 1], fontSize: 10, italic: true, bgColor: Color.FromArgb(217, 225, 242));
            currentRow += 2;

            // Headers
            var headers = new[] { "No", "Username", "Email", "Total Transactions", "Active Loans", "Overdue", "Last Activity" };
            for (int i = 0; i < headers.Length; i++)
            {
                worksheet.Cells[currentRow, i + 1].Value = headers[i];
                FormatCell(worksheet.Cells[currentRow, i + 1], bold: true, bgColor: Color.FromArgb(68, 114, 196), fontColor: Color.White);
            }
            currentRow++;

            // Data
            int no = 1;
            foreach (var user in users)
            {
                worksheet.Cells[currentRow, 1].Value = no++;
                worksheet.Cells[currentRow, 2].Value = user.Username;
                worksheet.Cells[currentRow, 3].Value = user.Email;
                worksheet.Cells[currentRow, 4].Value = user.TotalBorrows;
                worksheet.Cells[currentRow, 5].Value = user.CurrentlyBorrowed;
                worksheet.Cells[currentRow, 6].Value = user.OverdueBooks;
                worksheet.Cells[currentRow, 7].Value = user.LastActivity.AddHours(7).ToString("dd/MM/yyyy HH:mm");

                // Highlight overdue users
                if (user.OverdueBooks > 0)
                {
                    FormatCell(worksheet.Cells[currentRow, 6], fontColor: Color.Red, bold: true);
                }

                // Alternate row colors
                var bgColor = currentRow % 2 == 0 ? Color.FromArgb(242, 242, 242) : Color.White;
                for (int col = 1; col <= 7; col++)
                {
                    if (col != 6 || user.OverdueBooks == 0) // Don't override overdue formatting
                    {
                        FormatCell(worksheet.Cells[currentRow, col], bgColor: bgColor);
                    }
                }

                currentRow++;
            }

            // Summary footer
            currentRow++;
            worksheet.Cells[currentRow, 1, currentRow, 3].Merge = true;
            worksheet.Cells[currentRow, 1].Value = $"Total Users: {users.Count}";
            FormatCell(worksheet.Cells[currentRow, 1], bold: true, bgColor: Color.FromArgb(217, 225, 242));

            // Auto-fit columns
            worksheet.Cells[worksheet.Dimension.Address].AutoFitColumns();

            return await Task.FromResult(package.GetAsByteArray());
        }

        public async Task<byte[]> GenerateUsersPDF(List<ReportUserStatistic> users, string statusFilter, string loanFilter, string search)
        {
            using var memoryStream = new MemoryStream();
            var document = new iTextSharp.text.Document(iTextSharp.text.PageSize.A4.Rotate(), 25, 25, 30, 30);
            var writer = iTextSharp.text.pdf.PdfWriter.GetInstance(document, memoryStream);

            document.Open();

            // Fonts
            var titleFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA_BOLD, 16, new iTextSharp.text.BaseColor(0, 0, 0));
            var headerFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA_BOLD, 10, new iTextSharp.text.BaseColor(255, 255, 255));
            var normalFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA, 9, new iTextSharp.text.BaseColor(0, 0, 0));
            var smallFont = iTextSharp.text.FontFactory.GetFont(iTextSharp.text.FontFactory.HELVETICA, 8, new iTextSharp.text.BaseColor(128, 128, 128));

            // Title
            var title = new iTextSharp.text.Paragraph("USER MANAGEMENT REPORT", titleFont);
            title.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            title.SpacingAfter = 10f;
            document.Add(title);

            // Info
            var currentWIB = DateTime.UtcNow.AddHours(7);
            var filterInfo = $"Generated: {currentWIB:dd MMMM yyyy HH:mm:ss} WIB | Status: {statusFilter} | Loan: {loanFilter}";
            if (!string.IsNullOrEmpty(search))
                filterInfo += $" | Search: {search}";

            var info = new iTextSharp.text.Paragraph(filterInfo, smallFont);
            info.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            info.SpacingAfter = 20f;
            document.Add(info);

            // Table
            var table = new iTextSharp.text.pdf.PdfPTable(7);
            table.WidthPercentage = 100;
            table.SetWidths(new float[] { 5f, 20f, 25f, 15f, 12f, 10f, 13f });

            // Headers
            var headerBackground = new iTextSharp.text.BaseColor(68, 114, 196);
            string[] headers = { "No", "Username", "Email", "Total Trans.", "Active", "Overdue", "Last Activity" };

            foreach (var header in headers)
            {
                var cell = new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(header, headerFont));
                cell.BackgroundColor = headerBackground;
                cell.HorizontalAlignment = iTextSharp.text.Element.ALIGN_CENTER;
                cell.Padding = 5f;
                table.AddCell(cell);
            }

            // Data
            int no = 1;
            foreach (var user in users)
            {
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(no++.ToString(), normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(user.Username, normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(user.Email, normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(user.TotalBorrows.ToString(), normalFont)));
                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(user.CurrentlyBorrowed.ToString(), normalFont)));

                // Overdue with color
                var overdueCell = new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(user.OverdueBooks.ToString(), normalFont));
                if (user.OverdueBooks > 0)
                {
                    overdueCell.BackgroundColor = new iTextSharp.text.BaseColor(255, 200, 200);
                }
                overdueCell.HorizontalAlignment = iTextSharp.text.Element.ALIGN_CENTER;
                table.AddCell(overdueCell);

                table.AddCell(new iTextSharp.text.pdf.PdfPCell(new iTextSharp.text.Phrase(user.LastActivity.AddHours(7).ToString("dd/MM/yyyy"), normalFont)));
            }

            document.Add(table);

            // Footer
            var footer = new iTextSharp.text.Paragraph($"\nTotal Users: {users.Count}", normalFont);
            footer.Alignment = iTextSharp.text.Element.ALIGN_CENTER;
            document.Add(footer);

            document.Close();

            return await Task.FromResult(memoryStream.ToArray());
        }
    }
}