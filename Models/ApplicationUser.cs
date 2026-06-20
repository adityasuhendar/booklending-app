using Microsoft.AspNetCore.Identity;

namespace BookLendingApp.Models
{
    public class ApplicationUser : IdentityUser
    {
        public string FullName { get; set; } = string.Empty;
        // Add any other properties needed
    }
}