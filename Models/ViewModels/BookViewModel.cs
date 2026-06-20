using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace BookLendingApp.Models.ViewModels
{
    public class BookViewModel
    {
        public int BookId { get; set; }

        [Required]
        [Display(Name = "Title")]
        public string Title { get; set; }

        [Required]
        [Display(Name = "Author")]
        public string Author { get; set; }

        [Required]
        [Display(Name = "ISBN")]
        public string ISBN { get; set; }

        [Display(Name = "Description")]
        public string Description { get; set; }

        [Display(Name = "Cover Image")]
        public IFormFile CoverImage { get; set; }

        [Display(Name = "Current Cover")]
        public string ExistingCoverPath { get; set; }

        [Required]
        [Range(0, int.MaxValue)]
        [Display(Name = "Quantity")]
        public int Quantity { get; set; }

        [Display(Name = "Categories")]
        public List<int> SelectedCategories { get; set; }

        public List<Category> AvailableCategories { get; set; }
    }
}