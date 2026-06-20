using System;

namespace BookLendingApp.Models
{
    public class UserBorrowingReport
    {
        public string Title { get; set; }
        public string Author { get; set; }
        public DateTime BorrowDate { get; set; }
        public DateTime DueDate { get; set; }
        public DateTime? ReturnDate { get; set; }
        public string Status { get; set; }
        public string AdminName { get; set; }
    }
}