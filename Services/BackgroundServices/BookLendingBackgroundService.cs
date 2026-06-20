using BookLendingApp.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Configuration;

namespace BookLendingApp.Services.BackgroundServices
{
    public class BookLendingTimerService : BackgroundService
    {
        private readonly IServiceProvider _services;
        private readonly ILogger<BookLendingTimerService> _logger;
        private readonly IConfiguration _configuration;
        private Timer? _timer;
        private int _checkCounter = 0;
        private readonly DateTime _startTimeUTC;

        public BookLendingTimerService(
            IServiceProvider services,
            ILogger<BookLendingTimerService> logger,
            IConfiguration configuration)
        {
            _services = services;
            _logger = logger;
            _configuration = configuration;
            _startTimeUTC = DateTime.UtcNow;
        }

        protected override Task ExecuteAsync(CancellationToken stoppingToken)
        {
            var startTimeWIB = DateTime.UtcNow.AddHours(7);

            // Get configuration settings
            var checkIntervalSeconds = _configuration.GetValue<int>("AutoCancelSettings:CheckIntervalSeconds", 3600); // Default: 1 hour
            var expirationHours = _configuration.GetValue<int>("AutoCancelSettings:ExpirationHours", 24); // Default: 24 hours

            _logger.LogInformation("🚀 Auto-Cancel Service started at {TimeUTC} UTC ({TimeWIB} WIB)",
                _startTimeUTC, startTimeWIB);
            _logger.LogInformation("⚡ Settings: Check every {IntervalMinutes} minutes, expire after {ExpirationHours} hours",
                checkIntervalSeconds / 60, expirationHours);

            _timer = new Timer(
                async _ => await ExecuteTimerCallback(),
                null,
                TimeSpan.Zero, // Start immediately
                TimeSpan.FromSeconds(checkIntervalSeconds) // Check every hour (or configured interval)
            );

            var tcs = new TaskCompletionSource<bool>();
            stoppingToken.Register(() =>
            {
                var stopTimeUTC = DateTime.UtcNow;
                var stopTimeWIB = DateTime.UtcNow.AddHours(7);
                var totalRuntime = stopTimeUTC - _startTimeUTC;

                _logger.LogInformation("🤖 Auto-Cancel Service stopped at {TimeUTC} UTC ({TimeWIB} WIB) after {Runtime}",
                    stopTimeUTC, stopTimeWIB, totalRuntime);
                _logger.LogInformation("📊 Total checks performed: {TotalChecks}", _checkCounter);

                tcs.SetResult(true);
            });

            return tcs.Task;
        }

        private async Task ExecuteTimerCallback()
        {
            _checkCounter++;
            var currentTimeWIB = DateTime.UtcNow.AddHours(7);

            using var scope = _services.CreateScope();
            var borrowService = scope.ServiceProvider.GetRequiredService<BorrowService>();

            try
            {
                var expirationHours = _configuration.GetValue<int>("AutoCancelSettings:ExpirationHours", 24);

                _logger.LogInformation("🔄 Auto-cancel check #{CheckNumber} at {CurrentTime} WIB",
                    _checkCounter, currentTimeWIB);

                // Check pending transactions count
                var pendingCount = await borrowService.GetPendingTransactionsCountAsync();
                _logger.LogInformation("📋 Found {PendingCount} pending transaction(s)", pendingCount);

                if (pendingCount > 0)
                {
                    // Check transactions that will expire within 1 hour (early warning)
                    var warningThresholdSeconds = (expirationHours - 1) * 3600; // 1 hour before expiration
                    var nearExpiry = await borrowService.GetPendingTransactionsNearExpiryAsync(warningThresholdSeconds);

                    if (nearExpiry.Any())
                    {
                        _logger.LogWarning("⚠️ {Count} transaction(s) will expire within 1 hour", nearExpiry.Count);

                        // Log details of near-expiry transactions
                        foreach (var transaction in nearExpiry.Take(3)) // Log max 3 for brevity
                        {
                            var hoursOld = (DateTime.UtcNow - transaction.BorrowDate.AddHours(-7)).TotalHours;
                            _logger.LogWarning("  - Transaction #{TransactionId}: '{BookTitle}' by {Username} (Age: {Age:F1}h)",
                                transaction.TransactionId,
                                transaction.Book?.Title ?? "Unknown",
                                transaction.User?.Username ?? "Unknown",
                                hoursOld);
                        }

                        if (nearExpiry.Count > 3)
                        {
                            _logger.LogWarning("  ... and {AdditionalCount} more transactions", nearExpiry.Count - 3);
                        }
                    }
                }

                // Execute auto-cancel for transactions older than configured hours
                _logger.LogInformation("🚫 Executing auto-cancel for transactions older than {ExpirationHours} hours", expirationHours);
                var cancelledCount = await borrowService.CancelPendingTransactionsInHoursAsync(expirationHours);

                if (cancelledCount > 0)
                {
                    _logger.LogInformation("🎯 SUCCESS: Auto-cancelled {Count} transaction(s) older than {Hours} hours",
                        cancelledCount, expirationHours);
                }
                else
                {
                    _logger.LogInformation("✅ No transactions cancelled (none older than {Hours} hours)", expirationHours);
                }

                // Mark overdue transactions
                await borrowService.MarkOverdueTransactionsAsync();

                // Health status
                var uptime = DateTime.UtcNow - _startTimeUTC;
                var nextCheckTime = currentTimeWIB.AddSeconds(_configuration.GetValue<int>("AutoCancelSettings:CheckIntervalSeconds", 3600));

                _logger.LogInformation("📈 Health: Check #{Check} | Uptime: {UptimeHours:F1}h | Pending: {Pending} | Next: {NextCheck:yyyy-MM-dd HH:mm} WIB",
                    _checkCounter, uptime.TotalHours, pendingCount, nextCheckTime);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "❌ Error in timer callback at check #{CheckNumber}", _checkCounter);

                // Don't rethrow - let the service continue running
            }
        }

        public override void Dispose()
        {
            _timer?.Dispose();
            base.Dispose();
        }
    }
}