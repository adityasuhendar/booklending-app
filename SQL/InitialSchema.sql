-- InitialSchema.sql
-- Database creation script for Book Lending Application

-- Create Database (Run this separately if needed)
-- CREATE DATABASE BookLendingDB;
-- GO
-- USE BookLendingDB;
-- GO

-- Books table
CREATE TABLE Books (
    BookId INT PRIMARY KEY IDENTITY(1,1),
    Title NVARCHAR(255) NOT NULL,
    Author NVARCHAR(255) NOT NULL,
    ISBN NVARCHAR(50) NOT NULL,
    Description NVARCHAR(MAX),
    CoverImagePath NVARCHAR(255),
    Available BIT NOT NULL DEFAULT 1,
    CreatedDate DATETIME NOT NULL DEFAULT GETDATE()
);

-- Categories table
CREATE TABLE Categories (
    CategoryId INT PRIMARY KEY IDENTITY(1,1),
    Name NVARCHAR(100) NOT NULL,
    Description NVARCHAR(255)
);

-- BookCategories (many-to-many relationship)
CREATE TABLE BookCategories (
    BookId INT NOT NULL,
    CategoryId INT NOT NULL,
    PRIMARY KEY (BookId, CategoryId),
    FOREIGN KEY (BookId) REFERENCES Books(BookId) ON DELETE CASCADE,
    FOREIGN KEY (CategoryId) REFERENCES Categories(CategoryId) ON DELETE CASCADE
);

-- Users table (for all roles)
CREATE TABLE Users (
    UserId INT PRIMARY KEY IDENTITY(1,1),
    Username NVARCHAR(50) NOT NULL UNIQUE,
    PasswordHash NVARCHAR(255) NOT NULL,
    FullName NVARCHAR(100) NOT NULL,
    Email NVARCHAR(100) NOT NULL UNIQUE,
    Role NVARCHAR(20) NOT NULL CHECK (Role IN ('Superadmin', 'Admin', 'User')), 
    CreatedDate DATETIME NOT NULL DEFAULT GETDATE()
);

-- Transactions table
CREATE TABLE BorrowTransactions (
    TransactionId INT PRIMAR    Y KEY IDENTITY(1,1),
    BookId INT NOT NULL,
    UserId INT NOT NULL,
    BorrowDate DATETIME NOT NULL DEFAULT GETDATE(),
    DueDate DATETIME NOT NULL,
    ReturnDate DATETIME NULL,
    Status NVARCHAR(20) NOT NULL CHECK (Status IN ('Pending', 'Approved', 'Rejected', 'Returned', 'Cancelled')),
    AdminId INT NULL,
    ConfirmationDate DATETIME NULL,
    FOREIGN KEY (BookId) REFERENCES Books(BookId),
    FOREIGN KEY (UserId) REFERENCES Users(UserId),
    FOREIGN KEY (AdminId) REFERENCES Users(UserId)
);

-- Insert initial superadmin user
INSERT INTO Users (Username, PasswordHash, FullName, Email, Role)
VALUES ('adityasuhendarmana', 'AQAAAAEAACcQAAAAEAKLqfghH5YYX6dEPhXQILJ1rAJeQ3e7PcR8mMU09LK+LfpDXQhpJXisqiomaBrl8Q==', 'Aditya Suhendarmana', 'admin@booklending.com', 'Superadmin');

-- Insert sample categories
INSERT INTO Categories (Name, Description) 
VALUES 
('Fiction', 'Fictional literature'),
('Non-fiction', 'Non-fictional literature'),
('Science Fiction', 'Sci-Fi books'),
('Mystery', 'Mystery and detective stories'),
('History', 'Historical books'),
('Biography', 'Biographies and autobiographies'),
('Self-Help', 'Personal development books'),
('Business', 'Business and finance books');

-- Insert sample books
INSERT INTO Books (Title, Author, ISBN, Description, Available) 
VALUES 
('The Great Gatsby', 'F. Scott Fitzgerald', '9780743273565', 'A novel about the mysterious Jay Gatsby', 1),
('To Kill a Mockingbird', 'Harper Lee', '9780061120084', 'A novel about racial injustice in the American South', 1),
('1984', 'George Orwell', '9780451524935', 'A dystopian novel set in a totalitarian society', 1);

-- Add book categories
INSERT INTO BookCategories (BookId, CategoryId) 
VALUES 
(1, 1), -- The Great Gatsby - Fiction
(2, 1), -- To Kill a Mockingbird - Fiction
(3, 1), -- 1984 - Fiction
(3, 3); -- 1984 - Science Fiction