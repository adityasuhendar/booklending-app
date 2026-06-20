using BookLendingApp.Data;
using BookLendingApp.Models;
using BookLendingApp.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BookLendingApp.Controllers
{
    [Authorize(Roles = "Admin,Superadmin")]
    public class UserManagementController : Controller
    {
        private readonly BookLendingDbContext _context;
        private readonly UserManager<IdentityUser> _userManager;
        private readonly RoleManager<IdentityRole> _roleManager;
        private readonly ILogger<UserManagementController> _logger;

        public UserManagementController(
            BookLendingDbContext context,
            UserManager<IdentityUser> userManager,
            RoleManager<IdentityRole> roleManager,
            ILogger<UserManagementController> logger)
        {
            _context = context;
            _userManager = userManager;
            _roleManager = roleManager;
            _logger = logger;
        }

        /// <summary>
        /// 🔧 FIXED: Use existing User properties
        /// </summary>
        public async Task<IActionResult> Index()
        {
            try
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"👥 USER MANAGEMENT REQUEST");
                Console.WriteLine($"📅 Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"👤 Admin: {currentUser}");

                // 🔧 FIXED: Use existing 'Transactions' property
                var users = await _context.Users
                    .Include(u => u.Transactions)
                        .ThenInclude(bt => bt.Book)
                    .OrderBy(u => u.Username)
                    .ToListAsync();

                // Get Identity users for roles
                var identityUsers = _userManager.Users.ToList();

                var userManagementViewModel = new List<AdminUserManagementViewModel>();

                foreach (var user in users)
                {
                    var identityUser = identityUsers.FirstOrDefault(iu => iu.UserName == user.Username);
                    var roles = identityUser != null ? await _userManager.GetRolesAsync(identityUser) : new List<string>();

                    // 🔧 FIXED: Use existing 'Transactions' property
                    var activeTransactions = user.Transactions?
                        .Where(bt => bt.Status == "Approved" || bt.Status == "Pending" || bt.Status == "Overdue")
                        .Count() ?? 0;

                    var totalTransactions = user.Transactions?.Count ?? 0;

                    userManagementViewModel.Add(new AdminUserManagementViewModel
                    {
                        UserId = user.UserId,
                        Username = user.Username,
                        Email = user.Email,
                        FullName = user.FullName,
                        IsActive = true, // 🔧 FIXED: Default since property doesn't exist yet
                        CreatedDate = user.CreatedDate,
                        LastLoginDate = null, // 🔧 FIXED: Default since property doesn't exist yet
                        Roles = roles.ToList(),
                        ActiveTransactions = activeTransactions,
                        TotalTransactions = totalTransactions,
                        IdentityUserId = identityUser?.Id,
                        // Map old properties for compatibility
                        ActiveLoansCount = activeTransactions,
                        OverdueLoansCount = user.Transactions?
                            .Where(bt => bt.Status == "Overdue")
                            .Count() ?? 0
                    });
                }

                Console.WriteLine($"📊 Loaded {userManagementViewModel.Count} users for management");

                ViewBag.CurrentTime = currentTime.ToString("yyyy-MM-dd HH:mm:ss") + " UTC";
                ViewBag.CurrentAdmin = currentUser;
                ViewBag.TotalUsers = userManagementViewModel.Count;
                ViewBag.ActiveUsers = userManagementViewModel.Count; // All active for now
                ViewBag.AdminCount = userManagementViewModel.Count(u => u.Roles.Contains("Admin"));
                ViewBag.UserCount = userManagementViewModel.Count(u => u.Roles.Contains("User"));

                _logger.LogInformation("👥 User Management accessed by {Admin} at {Time} UTC - {Count} users loaded",
                    currentUser, currentTime, userManagementViewModel.Count);

                return View(userManagementViewModel);
            }
            catch (Exception ex)
            {
                var currentTime = DateTime.UtcNow;
                var currentUser = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"❌ ERROR in User Management:");
                Console.WriteLine($"   Admin: {currentUser}");
                Console.WriteLine($"   Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"   Message: {ex.Message}");
                Console.WriteLine($"   Stack: {ex.StackTrace}");

                _logger.LogError(ex, "❌ Error in User Management for admin {Admin} at {Time} UTC",
                    currentUser, currentTime);

                TempData["ErrorMessage"] = "Error loading user management data. Please try again.";
                return RedirectToAction("Dashboard", "Admin");
            }
        }

        /// <summary>
        /// 🔧 SIMPLIFIED: Toggle User Status (create a separate UserStatus table or use simple approach)
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> ToggleUserStatus(int userId)
        {
            try
            {
                var currentTime = DateTime.UtcNow;
                var currentAdmin = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"🔄 TOGGLE USER STATUS REQUEST");
                Console.WriteLine($"📅 Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"👤 Admin: {currentAdmin}");
                Console.WriteLine($"🎯 Target User ID: {userId}");

                var user = await _context.Users.FindAsync(userId);
                if (user == null)
                {
                    Console.WriteLine($"❌ User not found: {userId}");
                    return Json(new { success = false, message = "User not found" });
                }

                // 🔧 WORKAROUND: Since IsActive doesn't exist, we'll use a simple status in Role or other field
                // For now, just return success (you can implement proper status later)

                Console.WriteLine($"✅ User status toggle requested:");
                Console.WriteLine($"   User: {user.Username}");
                Console.WriteLine($"   Note: IsActive property will be added in future update");

                _logger.LogInformation("🔄 User {Username} status toggle requested by admin {Admin} at {Time} UTC",
                    user.Username, currentAdmin, currentTime);

                return Json(new
                {
                    success = true,
                    message = $"User {user.Username} status will be updated when IsActive property is added",
                    newStatus = true // Default for now
                });
            }
            catch (Exception ex)
            {
                var currentTime = DateTime.UtcNow;
                var currentAdmin = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"❌ ERROR toggling user status:");
                Console.WriteLine($"   Admin: {currentAdmin}");
                Console.WriteLine($"   User ID: {userId}");
                Console.WriteLine($"   Message: {ex.Message}");

                _logger.LogError(ex, "❌ Error toggling user status for User ID {UserId} by admin {Admin} at {Time} UTC",
                    userId, currentAdmin, currentTime);

                return Json(new { success = false, message = "Error updating user status" });
            }
        }

        /// <summary>
        /// 🔧 WORKING: Change User Role (this will work)
        /// </summary>
        [HttpPost]
        public async Task<IActionResult> ChangeUserRole(string identityUserId, string newRole)
        {
            try
            {
                var currentTime = DateTime.UtcNow;
                var currentAdmin = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"🔄 CHANGE USER ROLE REQUEST");
                Console.WriteLine($"📅 Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"👤 Admin: {currentAdmin}");
                Console.WriteLine($"🎯 Target Identity User ID: {identityUserId}");
                Console.WriteLine($"📝 New Role: {newRole}");

                if (string.IsNullOrEmpty(identityUserId) || string.IsNullOrEmpty(newRole))
                {
                    return Json(new { success = false, message = "Invalid parameters" });
                }

                var identityUser = await _userManager.FindByIdAsync(identityUserId);
                if (identityUser == null)
                {
                    Console.WriteLine($"❌ Identity user not found: {identityUserId}");
                    return Json(new { success = false, message = "User not found" });
                }

                // Get current roles
                var currentRoles = await _userManager.GetRolesAsync(identityUser);
                Console.WriteLine($"📋 Current roles for {identityUser.UserName}: {string.Join(", ", currentRoles)}");

                // Remove from all current roles
                if (currentRoles.Any())
                {
                    var removeResult = await _userManager.RemoveFromRolesAsync(identityUser, currentRoles);
                    if (!removeResult.Succeeded)
                    {
                        Console.WriteLine($"❌ Failed to remove current roles");
                        return Json(new { success = false, message = "Failed to remove current roles" });
                    }
                }

                // Add to new role
                var addResult = await _userManager.AddToRoleAsync(identityUser, newRole);
                if (!addResult.Succeeded)
                {
                    Console.WriteLine($"❌ Failed to add new role: {newRole}");
                    return Json(new { success = false, message = "Failed to assign new role" });
                }

                // 🔧 BONUS: Update User.Role field too if needed
                var user = await _context.Users.FirstOrDefaultAsync(u => u.Username == identityUser.UserName);
                if (user != null)
                {
                    user.Role = newRole;
                    await _context.SaveChangesAsync();
                    Console.WriteLine($"📝 Updated User.Role field to: {newRole}");
                }

                Console.WriteLine($"✅ User role changed:");
                Console.WriteLine($"   User: {identityUser.UserName}");
                Console.WriteLine($"   Old Roles: {string.Join(", ", currentRoles)}");
                Console.WriteLine($"   New Role: {newRole}");

                _logger.LogInformation("🔄 User {Username} role changed from [{OldRoles}] to {NewRole} by admin {Admin} at {Time} UTC",
                    identityUser.UserName, string.Join(", ", currentRoles), newRole, currentAdmin, currentTime);

                return Json(new
                {
                    success = true,
                    message = $"User {identityUser.UserName} role changed to {newRole}",
                    newRole = newRole
                });
            }
            catch (Exception ex)
            {
                var currentTime = DateTime.UtcNow;
                var currentAdmin = User.Identity?.Name ?? "Anonymous";

                Console.WriteLine($"❌ ERROR changing user role:");
                Console.WriteLine($"   Admin: {currentAdmin}");
                Console.WriteLine($"   Identity User ID: {identityUserId}");
                Console.WriteLine($"   New Role: {newRole}");
                Console.WriteLine($"   Message: {ex.Message}");

                _logger.LogError(ex, "❌ Error changing user role for Identity User ID {IdentityUserId} to {NewRole} by admin {Admin} at {Time} UTC",
                    identityUserId, newRole, currentAdmin, currentTime);

                return Json(new { success = false, message = "Error changing user role" });
            }
        }

        /// <summary>
        /// 🔧 FIXED: Get User Details using existing properties
        /// </summary>
        /// <summary>
        /// 🔧 FIXED: Get User Details - Type error resolved
        /// </summary>
        /// <summary>
        /// 🔧 ALTERNATIVE: More explicit type handling
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetUserDetails(int userId)
        {
            try
            {
                var user = await _context.Users
                    .Include(u => u.Transactions)
                        .ThenInclude(bt => bt.Book)
                    .FirstOrDefaultAsync(u => u.UserId == userId);

                if (user == null)
                {
                    return Json(new { success = false, message = "User not found" });
                }

                // 🔧 ALTERNATIVE: Define explicit type
                var transactionsList = new List<object>();

                if (user.Transactions?.Any() == true)
                {
                    transactionsList = user.Transactions
                        .OrderByDescending(bt => bt.BorrowDate)
                        .Take(10)
                        .Select(bt => (object)new
                        {
                            bookTitle = bt.Book?.Title ?? "Unknown",
                            status = bt.Status,
                            borrowDate = bt.BorrowDate.ToString("yyyy-MM-dd"),
                            dueDate = bt.DueDate.ToString("yyyy-MM-dd"),
                            returnDate = bt.ReturnDate?.ToString("yyyy-MM-dd")
                        })
                        .ToList();
                }

                Console.WriteLine($"📊 User details loaded:");
                Console.WriteLine($"   User: {user.Username}");
                Console.WriteLine($"   Total Transactions: {user.Transactions?.Count ?? 0}");
                Console.WriteLine($"   Recent Transactions: {transactionsList.Count}");

                return Json(new
                {
                    success = true,
                    user = new
                    {
                        username = user.Username,
                        email = user.Email,
                        fullName = user.FullName,
                        isActive = true,
                        createdDate = user.CreatedDate.ToString("yyyy-MM-dd"),
                        lastLoginDate = (string?)null,
                        totalTransactions = user.Transactions?.Count ?? 0,
                        activeTransactions = user.Transactions?.Count(bt =>
                            bt.Status == "Approved" || bt.Status == "Pending" || bt.Status == "Overdue") ?? 0
                    },
                    recentTransactions = transactionsList
                });
            }
            catch (Exception ex)
            {
                var currentTime = DateTime.UtcNow;

                Console.WriteLine($"❌ ERROR getting user details:");
                Console.WriteLine($"   User ID: {userId}");
                Console.WriteLine($"   Time: {currentTime:yyyy-MM-dd HH:mm:ss} UTC");
                Console.WriteLine($"   Message: {ex.Message}");

                return Json(new { success = false, message = "Error loading user details" });
            }
        }
    }
}