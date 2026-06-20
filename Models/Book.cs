// 📁 File: Models/Book.cs
// 🔧 REPLACE your existing Book.cs with this updated version

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookLendingApp.Models
{
    public class Book
    {
        public Book()
        {
            Title = string.Empty;
            Author = string.Empty;
            ISBN = string.Empty;
            Description = string.Empty;
            CoverImagePath = string.Empty;
            BookCategories = new List<BookCategory>();
            BorrowTransactions = new List<BorrowTransaction>();
        }

        public int BookId { get; set; }

        [Required]
        [StringLength(255)]
        public string Title { get; set; }

        [Required]
        [StringLength(255)]
        public string Author { get; set; }

        [StringLength(20)]
        public string ISBN { get; set; }

        public string? Description { get; set; }

        public string CoverImagePath { get; set; }

        [Required]
        [Range(0, int.MaxValue)]
        public int Quantity { get; set; }

        public DateTime CreatedDate { get; set; } = DateTime.UtcNow;

        // 🔒 FIX: RowVersion untuk concurrency control tanpa validation requirement
        [Timestamp]
        [ScaffoldColumn(false)] // Hide from forms
        public byte[]? RowVersion { get; set; }

        // Navigation properties
        public virtual ICollection<BookCategory> BookCategories { get; set; }
        public virtual ICollection<BorrowTransaction> BorrowTransactions { get; set; }
    }
}