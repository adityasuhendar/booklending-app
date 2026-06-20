-- StoredProcedures.sql
-- Stored Procedures for Book Lending Application

-- Get all books with their categories
CREATE PROCEDURE sp_GetAllBooks
AS
BEGIN
    SELECT b.BookId, b.Title, b.Author, b.ISBN, b.Description, b.CoverImagePath, b.Available, b.CreatedDate,
           STRING_AGG(c.Name, ', ') AS Categories
    FROM Books b
    LEFT JOIN BookCategories bc ON b.BookId = bc.BookId
    LEFT JOIN Categories c ON bc.CategoryId = c.CategoryId
    GROUP BY b.BookId, b.Title, b.Author, b.ISBN, b.Description, b.CoverImagePath, b.Available, b.CreatedDate
    ORDER BY b.Title
END;
GO

-- Get a book by ID
CREATE PROCEDURE sp_GetBookById
    @BookId INT
AS
BEGIN
    SELECT b.BookId, b.Title, b.Author, b.ISBN, b.Description, b.CoverImagePath, b.Available, b.CreatedDate
    FROM Books b
    WHERE b.BookId = @BookId
END;
GO

-- Insert a new book
CREATE PROCEDURE sp_InsertBook
    @Title NVARCHAR(255),
    @Author NVARCHAR(255),
    @ISBN NVARCHAR(50),
    @Description NVARCHAR(MAX),
    @CoverImagePath NVARCHAR(255),
    @Available BIT
AS
BEGIN
    INSERT INTO Books (Title, Author, ISBN, Description, CoverImagePath, Available)
    VALUES (@Title, @Author, @ISBN, @Description, @CoverImagePath, @Available)
    
    SELECT SCOPE_IDENTITY() AS BookId
END;
GO

-- Add book category association
CREATE PROCEDURE sp_AddBookCategories
    @BookId INT,
    @CategoryId INT
AS
BEGIN
    IF NOT EXISTS (SELECT 1 FROM BookCategories WHERE BookId = @BookId AND CategoryId = @CategoryId)
    BEGIN
        INSERT INTO BookCategories (BookId, CategoryId)
        VALUES (@BookId, @CategoryId)
    END
END;
GO

-- Create a new borrow transaction
CREATE PROCEDURE sp_CreateBorrowTransaction
    @BookId INT,
    @UserId INT,
    @DueDate DATETIME
AS
BEGIN
    DECLARE @Status NVARCHAR(20) = 'Pending'
    
    -- Check if book is available
    IF EXISTS (SELECT 1 FROM Books WHERE BookId = @BookId AND Available = 1)
    BEGIN
        -- Insert transaction
        INSERT INTO BorrowTransactions (BookId, UserId, BorrowDate, DueDate, Status)
        VALUES (@BookId, @UserId, GETDATE(), @DueDate, @Status)
        
        -- Update book availability
        UPDATE Books SET Available = 0 WHERE BookId = @BookId
        
        SELECT SCOPE_IDENTITY() AS TransactionId
    END
    ELSE
    BEGIN
        -- Return error code
        SELECT -1 AS TransactionId
    END
END;
GO

-- Confirm or reject a transaction
CREATE PROCEDURE sp_ConfirmTransaction
    @TransactionId INT,
    @AdminId INT,
    @Status NVARCHAR(20)
AS
BEGIN
    -- Update transaction status
    UPDATE BorrowTransactions
    SET Status = @Status,
        AdminId = @AdminId,
        ConfirmationDate = GETDATE()
    WHERE TransactionId = @TransactionId
    AND Status = 'Pending'
END;
GO

-- Auto-cancel pending transactions
CREATE PROCEDURE sp_CancelPendingTransactions
    @HourLimit INT  -- Number of hours after which to auto-cancel
AS
BEGIN
    DECLARE @CancelledStatus NVARCHAR(20) = 'Cancelled'
    
    -- Update transactions that have been pending for too long
    UPDATE BorrowTransactions
    SET Status = @CancelledStatus
    WHERE Status = 'Pending'
    AND DATEDIFF(HOUR, BorrowDate, GETDATE()) > @HourLimit
    
    -- Make associated books available again
    UPDATE b
    SET b.Available = 1
    FROM Books b
    INNER JOIN BorrowTransactions bt ON b.BookId = bt.BookId
    WHERE bt.Status = @CancelledStatus
    AND bt.ConfirmationDate IS NULL
END;
GO

-- Get user borrowing report with optional name filter
CREATE PROCEDURE sp_GetUserBorrowingReport
    @UserId INT,
    @NameFilter NVARCHAR(255) = NULL
AS
BEGIN
    SELECT
        b.Title,
        b.Author,
        bt.BorrowDate,
        bt.DueDate,
        bt.ReturnDate,
        bt.Status,
        u.FullName as AdminName
    FROM BorrowTransactions bt
    INNER JOIN Books b ON bt.BookId = b.BookId
    LEFT JOIN Users u ON bt.AdminId = u.UserId
    WHERE bt.UserId = @UserId
    AND (@NameFilter IS NULL OR b.Title LIKE '%' + @NameFilter + '%')
    ORDER BY bt.BorrowDate DESC
END;
GO

-- Return a borrowed book
CREATE PROCEDURE sp_ReturnBook
    @TransactionId INT,
    @AdminId INT
AS
BEGIN
    -- Update transaction status
    UPDATE BorrowTransactions
    SET Status = 'Returned',
        ReturnDate = GETDATE(),
        AdminId = @AdminId,
        ConfirmationDate = GETDATE()
    WHERE TransactionId = @TransactionId
    AND Status = 'Approved'
    
    -- Make the book available again
    UPDATE b
    SET b.Available = 1
    FROM Books b
    INNER JOIN BorrowTransactions bt ON b.BookId = bt.BookId
    WHERE bt.TransactionId = @TransactionId
END;
GO