using BookLendingApp.Models;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Data;
using Microsoft.Data.SqlClient;
using System.Threading.Tasks;

namespace BookLendingApp.Data
{
    public class BookLendingDbContext : DbContext
    {
        public BookLendingDbContext(DbContextOptions<BookLendingDbContext> options)
            : base(options)
        {
        }

        public DbSet<Book> Books { get; set; }
        public DbSet<Category> Categories { get; set; }
        public DbSet<BookCategory> BookCategories { get; set; }
        public DbSet<User> Users { get; set; }
        public DbSet<BorrowTransaction> BorrowTransactions { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // Configure Book entity with RowVersion for race condition protection
            modelBuilder.Entity<Book>(entity =>
            {
                entity.Property(e => e.Title).IsRequired().HasMaxLength(255);
                entity.Property(e => e.Author).IsRequired().HasMaxLength(255);
                entity.Property(e => e.ISBN).IsRequired().HasMaxLength(50);
                entity.Property(e => e.Description).IsRequired(false);
                entity.Property(e => e.CoverImagePath).IsRequired(false);
                entity.Property(e => e.Quantity).IsRequired().HasDefaultValue(1);
                entity.Property(e => e.CreatedDate).IsRequired().HasColumnType("datetime2(7)").HasDefaultValueSql("GETDATE()");

                // 🔒 ADD: Configure RowVersion for optimistic concurrency control
                entity.Property(e => e.RowVersion)
                    .IsRowVersion()
                    .IsConcurrencyToken();

                entity.HasIndex(e => e.ISBN).IsUnique();
            });

            // BookCategory many-to-many configuration
            modelBuilder.Entity<BookCategory>()
                .HasKey(bc => new { bc.BookId, bc.CategoryId });

            modelBuilder.Entity<BookCategory>()
                .HasOne(bc => bc.Book)
                .WithMany(b => b.BookCategories)
                .HasForeignKey(bc => bc.BookId);

            modelBuilder.Entity<BookCategory>()
                .HasOne(bc => bc.Category)
                .WithMany(c => c.BookCategories)
                .HasForeignKey(bc => bc.CategoryId);

            // Configure transaction relationships
            modelBuilder.Entity<BorrowTransaction>()
                .HasOne(bt => bt.User)
                .WithMany(u => u.Transactions)
                .HasForeignKey(bt => bt.UserId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<BorrowTransaction>()
                .HasOne(bt => bt.Admin)
                .WithMany(u => u.ApprovedTransactions)
                .HasForeignKey(bt => bt.AdminId)
                .OnDelete(DeleteBehavior.Restrict);

            // Configure BorrowTransaction Status
            modelBuilder.Entity<BorrowTransaction>()
                .Property(bt => bt.Status)
                .HasMaxLength(20)
                .IsRequired();
        }

        // 🔒 NEW: Race condition safe stored procedure
        public async Task<int> CreateBorrowTransactionSafeAsync(int bookId, int userId, DateTime dueDate)
        {
            var parameters = new[]
            {
                new SqlParameter("@BookId", bookId),
                new SqlParameter("@UserId", userId),
                new SqlParameter("@DueDate", dueDate),
                new SqlParameter("@TransactionId", SqlDbType.Int) { Direction = ParameterDirection.Output },
                new SqlParameter("@Result", SqlDbType.Int) { Direction = ParameterDirection.Output }
            };

            await Database.ExecuteSqlRawAsync(
                "EXEC sp_CreateBorrowTransactionSafe @BookId, @UserId, @DueDate, @TransactionId OUTPUT, @Result OUTPUT",
                parameters);

            var result = (int)parameters[4].Value; // Result code
            if (result == 0) // Success
            {
                return (int)parameters[3].Value; // TransactionId
            }
            else if (result == -1)
            {
                throw new InvalidOperationException("Book is not available for borrowing (insufficient quantity).");
            }
            else if (result == -2)
            {
                throw new InvalidOperationException("Book not found.");
            }
            else
            {
                throw new InvalidOperationException("Failed to create borrow transaction.");
            }
        }

        // Keep all existing methods...
        public List<BookWithCategories> GetAllBooks()
        {
            var result = new List<BookWithCategories>();

            using (var command = Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "sp_GetAllBooks";
                command.CommandType = CommandType.StoredProcedure;

                Database.OpenConnection();

                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        result.Add(new BookWithCategories
                        {
                            BookId = reader.GetInt32(reader.GetOrdinal("BookId")),
                            Title = reader.GetString(reader.GetOrdinal("Title")),
                            Author = reader.GetString(reader.GetOrdinal("Author")),
                            ISBN = reader.GetString(reader.GetOrdinal("ISBN")),
                            Description = reader.IsDBNull(reader.GetOrdinal("Description")) ? null : reader.GetString(reader.GetOrdinal("Description")),
                            CoverImagePath = reader.IsDBNull(reader.GetOrdinal("CoverImagePath")) ? null : reader.GetString(reader.GetOrdinal("CoverImagePath")),
                            Quantity = reader.GetInt32(reader.GetOrdinal("Quantity")),
                            CreatedDate = reader.GetDateTime(reader.GetOrdinal("CreatedDate")),
                            Categories = reader.IsDBNull(reader.GetOrdinal("Categories")) ? null : reader.GetString(reader.GetOrdinal("Categories"))
                        });
                    }
                }
            }

            return result;
        }

        public async Task<Book> GetBookByIdAsync(int bookId)
        {
            var parameter = new SqlParameter("@BookId", bookId);

            using (var command = Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "sp_GetBookById";
                command.CommandType = CommandType.StoredProcedure;
                command.Parameters.Add(parameter);

                await Database.OpenConnectionAsync();

                using (var reader = await command.ExecuteReaderAsync())
                {
                    if (await reader.ReadAsync())
                    {
                        return new Book
                        {
                            BookId = reader.GetInt32(reader.GetOrdinal("BookId")),
                            Title = reader.GetString(reader.GetOrdinal("Title")),
                            Author = reader.GetString(reader.GetOrdinal("Author")),
                            ISBN = reader.GetString(reader.GetOrdinal("ISBN")),
                            Description = reader.IsDBNull(reader.GetOrdinal("Description")) ? null : reader.GetString(reader.GetOrdinal("Description")),
                            CoverImagePath = reader.IsDBNull(reader.GetOrdinal("CoverImagePath")) ? null : reader.GetString(reader.GetOrdinal("CoverImagePath")),
                            Quantity = reader.GetInt32(reader.GetOrdinal("Quantity")),
                            CreatedDate = reader.GetDateTime(reader.GetOrdinal("CreatedDate"))
                        };
                    }
                    return null;
                }
            }
        }

        public async Task<int> InsertBookAsync(Book book)
        {
            var parameters = new[]
            {
                new SqlParameter("@Title", book.Title),
                new SqlParameter("@Author", book.Author),
                new SqlParameter("@ISBN", book.ISBN),
                new SqlParameter("@Description", (object)book.Description ?? DBNull.Value),
                new SqlParameter("@CoverImagePath", (object)book.CoverImagePath ?? DBNull.Value),
                new SqlParameter("@Quantity", book.Quantity),
                new SqlParameter("@BookId", SqlDbType.Int) { Direction = ParameterDirection.Output }
            };

            await Database.ExecuteSqlRawAsync(
                "EXEC sp_InsertBook @Title, @Author, @ISBN, @Description, @CoverImagePath, @Quantity, @BookId OUTPUT",
                parameters);

            return (int)parameters[6].Value;
        }

        public async Task UpdateBookAsync(Book book)
        {
            var parameters = new[]
            {
                new SqlParameter("@BookId", book.BookId),
                new SqlParameter("@Title", book.Title),
                new SqlParameter("@Author", book.Author),
                new SqlParameter("@ISBN", book.ISBN),
                new SqlParameter("@Description", (object)book.Description ?? DBNull.Value),
                new SqlParameter("@CoverImagePath", (object)book.CoverImagePath ?? DBNull.Value),
                new SqlParameter("@Quantity", book.Quantity)
            };

            await Database.ExecuteSqlRawAsync(
                "EXEC sp_UpdateBook @BookId, @Title, @Author, @ISBN, @Description, @CoverImagePath, @Quantity",
                parameters);
        }

        public async Task DeleteBookAsync(int bookId)
        {
            var parameter = new SqlParameter("@BookId", bookId);
            await Database.ExecuteSqlRawAsync("EXEC sp_DeleteBook @BookId", parameter);
        }

        public async Task<List<Book>> SearchBooksAsync(string searchTerm)
        {
            var parameter = new SqlParameter("@SearchTerm", searchTerm);
            var results = new List<Book>();

            using (var command = Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "sp_SearchBooks";
                command.CommandType = CommandType.StoredProcedure;
                command.Parameters.Add(parameter);

                await Database.OpenConnectionAsync();

                using (var reader = await command.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        results.Add(new Book
                        {
                            BookId = reader.GetInt32(reader.GetOrdinal("BookId")),
                            Title = reader.GetString(reader.GetOrdinal("Title")),
                            Author = reader.GetString(reader.GetOrdinal("Author")),
                            ISBN = reader.GetString(reader.GetOrdinal("ISBN")),
                            Description = reader.IsDBNull(reader.GetOrdinal("Description")) ? null : reader.GetString(reader.GetOrdinal("Description")),
                            CoverImagePath = reader.IsDBNull(reader.GetOrdinal("CoverImagePath")) ? null : reader.GetString(reader.GetOrdinal("CoverImagePath")),
                            Quantity = reader.GetInt32(reader.GetOrdinal("Quantity")),
                            CreatedDate = reader.GetDateTime(reader.GetOrdinal("CreatedDate"))
                        });
                    }
                }
            }

            return results;
        }

        public async Task AddBookCategoryAsync(int bookId, int categoryId)
        {
            var parameters = new[]
            {
                new SqlParameter("@BookId", bookId),
                new SqlParameter("@CategoryId", categoryId)
            };

            await Database.ExecuteSqlRawAsync("EXEC sp_AddBookCategories @BookId, @CategoryId", parameters);
        }

        public async Task RemoveBookCategoryAsync(int bookId, int categoryId)
        {
            var parameters = new[]
            {
                new SqlParameter("@BookId", bookId),
                new SqlParameter("@CategoryId", categoryId)
            };

            await Database.ExecuteSqlRawAsync("EXEC sp_RemoveBookCategory @BookId, @CategoryId", parameters);
        }

        public async Task<int> CreateBorrowTransactionAsync(BorrowTransaction transaction)
        {
            var parameters = new[]
            {
                new SqlParameter("@BookId", transaction.BookId),
                new SqlParameter("@UserId", transaction.UserId),
                new SqlParameter("@DueDate", transaction.DueDate),
                new SqlParameter("@TransactionId", SqlDbType.Int) { Direction = ParameterDirection.Output }
            };

            await Database.ExecuteSqlRawAsync(
                "EXEC sp_CreateBorrowTransaction @BookId, @UserId, @DueDate, @TransactionId OUTPUT",
                parameters);

            return (int)parameters[3].Value;
        }

        public async Task ConfirmTransactionAsync(int transactionId, int adminId, string status)
        {
            var parameters = new[]
            {
                new SqlParameter("@TransactionId", transactionId),
                new SqlParameter("@AdminId", adminId),
                new SqlParameter("@Status", status)
            };

            await Database.ExecuteSqlRawAsync(
                "EXEC sp_ConfirmTransaction @TransactionId, @AdminId, @Status",
                parameters);
        }

        public async Task ReturnBookAsync(int transactionId, int adminId)
        {
            var parameters = new[]
            {
                new SqlParameter("@TransactionId", transactionId),
                new SqlParameter("@AdminId", adminId)
            };

            await Database.ExecuteSqlRawAsync(
                "EXEC sp_ReturnBook @TransactionId, @AdminId",
                parameters);
        }

        public async Task MarkTransactionsOverdueAsync()
        {
            await Database.ExecuteSqlRawAsync("EXEC sp_MarkTransactionsOverdue");
        }

        public async Task CancelPendingTransactionsAsync(int hourLimit)
        {
            var parameter = new SqlParameter("@HourLimit", hourLimit);
            await Database.ExecuteSqlRawAsync("EXEC sp_CancelPendingTransactions @HourLimit", parameter);
        }

        public async Task<List<UserBorrowingReport>> GetUserBorrowingReportAsync(int userId, string nameFilter = null)
        {
            var result = new List<UserBorrowingReport>();

            using (var command = Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "sp_GetUserBorrowingReport";
                command.CommandType = CommandType.StoredProcedure;

                command.Parameters.Add(new SqlParameter("@UserId", userId));
                command.Parameters.Add(new SqlParameter("@NameFilter", nameFilter ?? (object)DBNull.Value));

                await Database.OpenConnectionAsync();

                using (var reader = await command.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        result.Add(new UserBorrowingReport
                        {
                            Title = reader.GetString(reader.GetOrdinal("Title")),
                            Author = reader.GetString(reader.GetOrdinal("Author")),
                            BorrowDate = reader.GetDateTime(reader.GetOrdinal("BorrowDate")),
                            DueDate = reader.GetDateTime(reader.GetOrdinal("DueDate")),
                            ReturnDate = reader.IsDBNull(reader.GetOrdinal("ReturnDate")) ? null : (DateTime?)reader.GetDateTime(reader.GetOrdinal("ReturnDate")),
                            Status = reader.GetString(reader.GetOrdinal("Status")),
                            AdminName = reader.IsDBNull(reader.GetOrdinal("AdminName")) ? null : reader.GetString(reader.GetOrdinal("AdminName"))
                        });
                    }
                }
            }

            return result;
        }

        public async Task<List<OverdueBookDetails>> GetOverdueBooksAsync()
        {
            var overdueBooks = new List<OverdueBookDetails>();

            using (var command = Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "sp_GetOverdueBooks";
                command.CommandType = CommandType.StoredProcedure;

                await Database.OpenConnectionAsync();

                using (var reader = await command.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        overdueBooks.Add(new OverdueBookDetails
                        {
                            BookId = reader.GetInt32(reader.GetOrdinal("BookId")),
                            Title = reader.GetString(reader.GetOrdinal("Title")),
                            Author = reader.GetString(reader.GetOrdinal("Author")),
                            UserId = reader.GetInt32(reader.GetOrdinal("UserId")),
                            BorrowerName = reader.GetString(reader.GetOrdinal("BorrowerName")),
                            Email = reader.GetString(reader.GetOrdinal("Email")),
                            TransactionId = reader.GetInt32(reader.GetOrdinal("TransactionId")),
                            BorrowDate = reader.GetDateTime(reader.GetOrdinal("BorrowDate")),
                            DueDate = reader.GetDateTime(reader.GetOrdinal("DueDate")),
                            DaysOverdue = reader.GetInt32(reader.GetOrdinal("DaysOverdue"))
                        });
                    }
                }
            }

            return overdueBooks;
        }

        public async Task<List<PopularBook>> GetPopularBooksAsync(int limit = 10)
        {
            var parameter = new SqlParameter("@Limit", limit);
            var popularBooks = new List<PopularBook>();

            using (var command = Database.GetDbConnection().CreateCommand())
            {
                command.CommandText = "sp_GetPopularBooks";
                command.CommandType = CommandType.StoredProcedure;
                command.Parameters.Add(parameter);

                await Database.OpenConnectionAsync();

                using (var reader = await command.ExecuteReaderAsync())
                {
                    while (await reader.ReadAsync())
                    {
                        popularBooks.Add(new PopularBook
                        {
                            BookId = reader.GetInt32(reader.GetOrdinal("BookId")),
                            Title = reader.GetString(reader.GetOrdinal("Title")),
                            Author = reader.GetString(reader.GetOrdinal("Author")),
                            ISBN = reader.GetString(reader.GetOrdinal("ISBN")),
                            BorrowCount = reader.GetInt32(reader.GetOrdinal("BorrowCount"))
                        });
                    }
                }
            }

            return popularBooks;
        }

        // Public classes for stored procedure results
        public class BookWithCategories
        {
            public int BookId { get; set; }
            public string Title { get; set; }
            public string Author { get; set; }
            public string ISBN { get; set; }
            public string Description { get; set; }
            public string CoverImagePath { get; set; }
            public int Quantity { get; set; }
            public DateTime CreatedDate { get; set; }
            public string Categories { get; set; }
        }

        public class OverdueBookDetails
        {
            public int BookId { get; set; }
            public string Title { get; set; }
            public string Author { get; set; }
            public int UserId { get; set; }
            public string BorrowerName { get; set; }
            public string Email { get; set; }
            public int TransactionId { get; set; }
            public DateTime BorrowDate { get; set; }
            public DateTime DueDate { get; set; }
            public int DaysOverdue { get; set; }
        }

        public class PopularBook
        {
            public int BookId { get; set; }
            public string Title { get; set; }
            public string Author { get; set; }
            public string ISBN { get; set; }
            public int BorrowCount { get; set; }
        }
    }
}