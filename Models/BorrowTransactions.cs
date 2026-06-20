using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace BookLendingApp.Models
{
    public class BorrowTransaction
    {
        [Key]
        public int TransactionId { get; set; }

        [Required]
        public int BookId { get; set; }

        [Required]
        public int UserId { get; set; }

        public int? AdminId { get; set; }

        [Required]
        public DateTime BorrowDate { get; set; } = DateTime.UtcNow;

        public DateTime? ReturnDate { get; set; }

        [Required]
        public DateTime DueDate { get; set; }

        [Required]
        [StringLength(20)]
        public string Status { get; set; } = "Pending"; // Pending, Approved, Borrowed, Returned, Overdue, Cancelled


        // Navigation properties
        [ForeignKey("BookId")]
        public virtual Book? Book { get; set; }

        [ForeignKey("UserId")]
        public virtual User? User { get; set; }

        [ForeignKey("AdminId")]
        public virtual User? Admin { get; set; }

        // Property computed untuk menggantikan CreatedDate
        [NotMapped]
        public DateTime CreatedDate => BorrowDate;

        // Property computed untuk Notes (sementara)
        [StringLength(2000)]
        public string? Notes { get; set; }
    }
}