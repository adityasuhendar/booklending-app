using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BookLendingApp.Data;
using BookLendingApp.Models;
using Microsoft.EntityFrameworkCore;

namespace BookLendingApp.Services
{
    public class BookService
    {
        private readonly BookLendingDbContext _context;
        private readonly IWebHostEnvironment _environment;

        public BookService(BookLendingDbContext context, IWebHostEnvironment environment)
        {
            _context = context;
            _environment = environment;
        }

        public async Task<(List<Book> Books, int TotalPages)> GetFilteredBooksAsync(
            string titleFilter, string authorFilter, int categoryFilter, int page, int pageSize)
        {
            // Query to get books with categories
            var booksQuery = _context.Books.AsQueryable();

            // Apply Title filter
            if (!string.IsNullOrEmpty(titleFilter))
            {
                booksQuery = booksQuery.Where(b => b.Title.Contains(titleFilter));
            }

            // Apply Author filter
            if (!string.IsNullOrEmpty(authorFilter))
            {
                booksQuery = booksQuery.Where(b => b.Author.Contains(authorFilter));
            }

            // Apply Category filter
            if (categoryFilter > 0)
            {
                booksQuery = booksQuery.Where(b => b.BookCategories.Any(bc => bc.CategoryId == categoryFilter));
            }

            // Count total items for pagination
            int totalItems = await booksQuery.CountAsync();
            int totalPages = (int)Math.Ceiling(totalItems / (double)pageSize);

            // Get books for current page
            var books = await booksQuery
                .Include(b => b.BookCategories)
                .ThenInclude(bc => bc.Category)
                .OrderByDescending(b => b.CreatedDate)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .ToListAsync();

            return (books, totalPages);
        }

        public async Task<List<Book>> GetAllBooksAsync()
        {
            return await _context.Books
                .Include(b => b.BookCategories)
                .ThenInclude(bc => bc.Category)
                .ToListAsync();
        }

        public async Task<List<Book>> SearchBooksAsync(string searchString)
        {
            return await _context.Books
                .Where(b => b.Title.Contains(searchString) || b.Author.Contains(searchString) || b.Description.Contains(searchString))
                .Include(b => b.BookCategories)
                .ThenInclude(bc => bc.Category)
                .ToListAsync();
        }

        public async Task<Book?> GetBookByIdAsync(int id)
        {
            return await _context.Books
                .Include(b => b.BookCategories)
                .ThenInclude(bc => bc.Category)
                .FirstOrDefaultAsync(b => b.BookId == id);
        }

        public async Task AddBookAsync(Book book, IFormFile? coverImage, List<int>? selectedCategories)
        {
            // Handle cover image
            if (coverImage != null && coverImage.Length > 0)
            {
                book.CoverImagePath = await SaveCoverImageAsync(coverImage);
            }
            else
            {
                book.CoverImagePath = "/images/covers/default-book.jpg";
            }

            // Set creation date
            book.CreatedDate = DateTime.UtcNow;

            // Add the book to the database
            await _context.Books.AddAsync(book);
            await _context.SaveChangesAsync();

            // Add categories if selected
            if (selectedCategories != null && selectedCategories.Any())
            {
                foreach (var categoryId in selectedCategories)
                {
                    _context.BookCategories.Add(new BookCategory
                    {
                        BookId = book.BookId,
                        CategoryId = categoryId
                    });
                }

                await _context.SaveChangesAsync();
            }
        }

        // 🔧 UNIFIED UpdateBookAsync method with concurrency and race condition handling
        public async Task UpdateBookAsync(Book book, IFormFile? coverImage, List<int>? selectedCategories)
        {
            Console.WriteLine($"=== UPDATE BOOK SERVICE ===");
            Console.WriteLine($"📅 Time: {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss} UTC");
            Console.WriteLine($"📚 Book ID: {book.BookId}");
            Console.WriteLine($"📚 Book Title: {book.Title}");
            Console.WriteLine($"🖼️ coverImage: {(coverImage == null ? "NULL" : $"{coverImage.FileName} ({coverImage.Length} bytes)")}");

            try
            {
                // Get current book with RowVersion for concurrency check
                var existingBook = await _context.Books
                    .Include(b => b.BookCategories)
                    .FirstOrDefaultAsync(b => b.BookId == book.BookId);

                if (existingBook == null)
                {
                    throw new InvalidOperationException("Book not found.");
                }

                Console.WriteLine($"✅ Found existing book: {existingBook.Title}");
                Console.WriteLine($"🖼️ Existing cover in DB: {existingBook.CoverImagePath ?? "null"}");

                // 🔧 Store existing cover path BEFORE any processing
                string finalCoverImagePath = existingBook.CoverImagePath; // Keep existing by default

                // Update book properties
                existingBook.Title = book.Title;
                existingBook.Author = book.Author;
                existingBook.ISBN = book.ISBN;
                existingBook.Description = book.Description;
                existingBook.Quantity = book.Quantity;

                // 🔧 Handle cover image update
                if (coverImage != null && coverImage.Length > 0)
                {
                    Console.WriteLine($"📤 Processing new cover image: {coverImage.FileName}");

                    // Delete old image if exists and not default
                    if (!string.IsNullOrEmpty(existingBook.CoverImagePath))
                    {
                        DeleteCoverImage(existingBook.CoverImagePath);
                    }

                    // Save new image
                    finalCoverImagePath = await SaveCoverImageAsync(coverImage);
                    Console.WriteLine($"✅ New image saved: {finalCoverImagePath}");
                }
                else
                {
                    Console.WriteLine($"📝 No new image uploaded, keeping existing: {finalCoverImagePath ?? "null"}");
                }

                // Set final cover image path
                existingBook.CoverImagePath = finalCoverImagePath;

                // 🔧 Update categories
                // First, remove all existing categories for this book
                var existingCategories = await _context.BookCategories
                    .Where(bc => bc.BookId == book.BookId)
                    .ToListAsync();

                _context.BookCategories.RemoveRange(existingCategories);

                // Then add the new categories
                if (selectedCategories != null && selectedCategories.Any())
                {
                    foreach (var categoryId in selectedCategories)
                    {
                        _context.BookCategories.Add(new BookCategory
                        {
                            BookId = book.BookId,
                            CategoryId = categoryId
                        });
                    }

                    Console.WriteLine($"📝 Updated categories: [{string.Join(", ", selectedCategories)}]");
                }
                else
                {
                    Console.WriteLine($"📝 No categories selected, removed all categories");
                }

                Console.WriteLine($"📝 Final book properties:");
                Console.WriteLine($"   Title: {existingBook.Title}");
                Console.WriteLine($"   Author: {existingBook.Author}");
                Console.WriteLine($"   ISBN: {existingBook.ISBN}");
                Console.WriteLine($"   Quantity: {existingBook.Quantity}");
                Console.WriteLine($"   Cover: {existingBook.CoverImagePath ?? "null"}");

                // Save with concurrency check
                await _context.SaveChangesAsync();
                Console.WriteLine($"✅ Book '{existingBook.Title}' updated successfully!");
            }
            catch (DbUpdateConcurrencyException ex)
            {
                Console.WriteLine($"⚠️ Concurrency conflict during book update: {ex.Message}");
                throw; // Let controller handle this
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Error updating book: {ex.Message}");
                throw;
            }
        }

        public async Task DeleteBookAsync(int id)
        {
            var book = await _context.Books
                .Include(b => b.BookCategories)
                .FirstOrDefaultAsync(b => b.BookId == id);

            if (book == null)
            {
                throw new Exception("Book not found.");
            }

            // Check if the book is being borrowed
            bool isBeingBorrowed = await _context.BorrowTransactions
                .AnyAsync(bt => bt.BookId == id && bt.ReturnDate == null);

            if (isBeingBorrowed)
            {
                throw new Exception("Cannot delete book as it is currently borrowed.");
            }

            // Delete the book's cover image if it's not the default
            if (!string.IsNullOrEmpty(book.CoverImagePath))
            {
                DeleteCoverImage(book.CoverImagePath);
            }

            // Remove all categories for this book
            _context.BookCategories.RemoveRange(book.BookCategories);

            // Remove the book
            _context.Books.Remove(book);
            await _context.SaveChangesAsync();
        }

        // 🔒 OLD method - keep for backward compatibility but mark as obsolete
        [Obsolete("Use RequestBookBorrowSafeAsync instead for race condition protection")]
        public async Task RequestBookBorrowAsync(int bookId, int userId)
        {
            await RequestBookBorrowSafeAsync(bookId, userId);
        }

        // 🔒 NEW: Race condition safe borrow method
        public async Task RequestBookBorrowSafeAsync(int bookId, int userId)
        {
            Console.WriteLine($"🚀 Starting safe borrow request for BookId: {bookId}, UserId: {userId}");

            // Validasi user belum meminjam buku yang sama
            var existingBorrow = await _context.BorrowTransactions
                .Where(bt => bt.BookId == bookId && bt.UserId == userId &&
                            (bt.Status == "Pending" || bt.Status == "Approved"))
                .FirstOrDefaultAsync();

            if (existingBorrow != null)
            {
                throw new InvalidOperationException("You already have a pending or active borrow request for this book.");
            }

            // 🔒 Gunakan stored procedure yang race-condition safe
            var dueDate = DateTime.UtcNow.AddDays(14); // 2 weeks lending period

            try
            {
                var transactionId = await _context.CreateBorrowTransactionSafeAsync(bookId, userId, dueDate);
                Console.WriteLine($"✅ Successfully created transaction ID: {transactionId}");
            }
            catch (InvalidOperationException ex)
            {
                Console.WriteLine($"❌ Business logic error: {ex.Message}");
                throw; // Re-throw business logic exceptions
            }
            catch (Exception ex)
            {
                Console.WriteLine($"❌ Unexpected error in safe borrow: {ex.Message}");
                throw new InvalidOperationException("Failed to process borrow request. Please try again.");
            }
        }

        public async Task ApproveBookRequestAsync(int transactionId, int adminId)
        {
            var transaction = await _context.BorrowTransactions
                .Include(bt => bt.Book)
                .FirstOrDefaultAsync(bt => bt.TransactionId == transactionId);

            if (transaction == null)
            {
                throw new Exception("Transaction not found.");
            }

            if (transaction.Status != "Pending")
            {
                throw new Exception("Only pending transactions can be approved.");
            }

            if (transaction.Book.Quantity <= 0)
            {
                throw new Exception("Book is not available for borrowing.");
            }

            // Update transaction
            transaction.AdminId = adminId;
            transaction.Status = "Approved";
            transaction.BorrowDate = DateTime.UtcNow;
            transaction.DueDate = DateTime.UtcNow.AddDays(14); // 2 weeks loan period

            // Update book quantity
            transaction.Book.Quantity--;

            await _context.SaveChangesAsync();
        }

        // 🔧 HELPER METHODS for image handling

        /// <summary>
        /// Save cover image to disk and return the path
        /// </summary>
        private async Task<string> SaveCoverImageAsync(IFormFile coverImage)
        {
            string uploadsFolder = Path.Combine(_environment.WebRootPath, "images", "covers");
            Directory.CreateDirectory(uploadsFolder); // Ensure directory exists

            string uniqueFileName = Guid.NewGuid().ToString() + "_" + coverImage.FileName;
            string filePath = Path.Combine(uploadsFolder, uniqueFileName);

            using (var fileStream = new FileStream(filePath, FileMode.Create))
            {
                await coverImage.CopyToAsync(fileStream);
            }

            return "/images/covers/" + uniqueFileName;
        }

        /// <summary>
        /// Delete cover image from disk (skip if default image)
        /// </summary>
        private void DeleteCoverImage(string coverImagePath)
        {
            if (string.IsNullOrEmpty(coverImagePath) ||
                coverImagePath == "/images/covers/default-book.jpg")
            {
                return; // Don't delete default image
            }

            try
            {
                var fullPath = Path.Combine(_environment.WebRootPath,
                    coverImagePath.TrimStart('/').Replace('/', Path.DirectorySeparatorChar));

                if (System.IO.File.Exists(fullPath))
                {
                    System.IO.File.Delete(fullPath);
                    Console.WriteLine($"🗑️ Deleted old image: {coverImagePath}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"⚠️ Could not delete image {coverImagePath}: {ex.Message}");
                // Don't fail the operation if we can't delete the file
            }
        }
    }
}