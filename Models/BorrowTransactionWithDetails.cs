// Models/BorrowTransactionWithDetails.cs
public class BorrowTransactionWithDetails
{
    public string Title { get; set; }
    public string Author { get; set; }
    public DateTime BorrowDate { get; set; }
    public DateTime DueDate { get; set; }
    public DateTime? ReturnDate { get; set; }
    public string Status { get; set; }
    public string AdminName { get; set; }
    public int BookId { get; set; }
    public int UserId { get; set; }
    public string BorrowerName { get; set; }
    public string Email { get; set; }
    public int TransactionId { get; set; }
    public int? DaysOverdue { get; set; }
}