using System;
using System.Collections.Generic;

namespace BookLendingApp.Models.ViewModels
{
    public class BorrowViewModel
    {
        public int TransactionId { get; set; }
        public string BookTitle { get; set; }
        public string BookAuthor { get; set; }
        public string BorrowerName { get; set; }
        public DateTime BorrowDate { get; set; }
        public DateTime DueDate { get; set; }
        public string Status { get; set; }
    }
}