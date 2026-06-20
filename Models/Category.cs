using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace BookLendingApp.Models
{
    public class Category
    {
        public Category()
        {
            Name = string.Empty;
            Description = string.Empty;
            BookCategories = new List<BookCategory>();
        }

        public int CategoryId { get; set; }

        [Required]
        [StringLength(100)]
        public string Name { get; set; }

        [StringLength(255)]
        public string? Description { get; set; }

        public virtual ICollection<BookCategory> BookCategories { get; set; }
    }
}