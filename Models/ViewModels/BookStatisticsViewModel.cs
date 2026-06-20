namespace BookLendingApp.ViewModels
{
    public class BookStatisticsViewModel
    {
        public int BookId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Author { get; set; } = string.Empty;
        public int AvailableQuantity { get; set; }
        public int TotalBorrows { get; set; }
        public int CurrentlyBorrowed { get; set; }
        public string Categories { get; set; } = string.Empty;
    }
}