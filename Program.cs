using BookLendingApp.Data;
using BookLendingApp.Models;
using BookLendingApp.Services;
using BookLendingApp.Services.BackgroundServices;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container
// Configure database context
builder.Services.AddDbContext<BookLendingDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Add HttpContextAccessor for accessing HttpContext in services
builder.Services.AddHttpContextAccessor();
// Add this line with other services
builder.Services.AddScoped<IReportService, ReportService>();
// Add standard cookie authentication (without Identity)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.HttpOnly = true;
        options.ExpireTimeSpan = TimeSpan.FromHours(3);
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.SlidingExpiration = true;
    });

// Add authorization policies
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("AdminOnly", policy => policy.RequireRole("Admin", "Superadmin"));
    options.AddPolicy("SuperadminOnly", policy => policy.RequireRole("Superadmin"));
});

// Register application services
builder.Services.AddScoped<BookService>();
builder.Services.AddScoped<BorrowService>();

// Add background service for scheduled tasks
builder.Services.AddHostedService<BookLendingTimerService>();

// Add controllers and views
builder.Services.AddControllersWithViews();
builder.Services.AddRazorPages();

// Configure HTTP request pipeline
var app = builder.Build();

// Configure the HTTP request pipeline
if (app.Environment.IsDevelopment())
{
    app.UseDeveloperExceptionPage();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseAuthentication(); // Must come before UseAuthorization
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");
app.MapRazorPages();

// Create database if not exists
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<BookLendingDbContext>();
        context.Database.EnsureCreated();

        // Optional: Seed initial data
        // await SeedData.InitializeAsync(services);
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred creating the DB.");
    }
}

app.Run();