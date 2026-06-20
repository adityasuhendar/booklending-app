using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace BookLendingApp.Models
{
    public class User
    {
        public int UserId { get; set; }

        [Required]
        [StringLength(100)]
        public string Username { get; set; }
        public string PasswordHash { get; set; } = string.Empty;
        [Required]
        [StringLength(255)]
        public string FullName { get; set; }

        [Required]
        [EmailAddress]
        public string Email { get; set; }

        //[Required]
        // Change these lines in your User model
        //[Phone]
        //public string? PhoneNumber { get; set; } // Make nullable

        //[StringLength(255)]
        //public string? Address { get; set; } // Make nullable

        public string Role { get; set; }

        public DateTime CreatedDate { get; set; }

        public ICollection<BorrowTransaction> Transactions { get; set; }
        public ICollection<BorrowTransaction> ApprovedTransactions { get; set; }
    }
}