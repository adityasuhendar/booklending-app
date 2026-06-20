using BookLendingApp.Models;

namespace BookLendingApp.ViewModels
{
    public class CategoryBooksViewModel
    {
        public Category Category { get; set; } = new Category();
        public List<Book> Books { get; set; } = new List<Book>();
        public int TotalBooks { get; set; }
        public int AvailableBooks { get; set; }
        public int BorrowedBooks { get; set; }
    }
}