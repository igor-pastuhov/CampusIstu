using Microsoft.EntityFrameworkCore;

namespace CampusIstu.Data;

public sealed class DemoResetService(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    ILogger<DemoResetService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var seconds = configuration.GetValue("Campus:ResetIntervalSeconds", 3600);
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(seconds, 1, 86_400)));

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var db = scope.ServiceProvider.GetRequiredService<CampusDb>();
                await using var transaction = await db.Database.BeginTransactionAsync(stoppingToken);
                await db.Set<BookingSlot>().ExecuteDeleteAsync(stoppingToken);
                await db.Bookings.ExecuteDeleteAsync(stoppingToken);
                await db.Set<TicketEvent>().ExecuteDeleteAsync(stoppingToken);
                await db.Tickets.ExecuteDeleteAsync(stoppingToken);
                await db.Notifications.ExecuteDeleteAsync(stoppingToken);
                await transaction.CommitAsync(stoppingToken);
                logger.LogInformation("Cleared demo bookings, support tickets and notifications.");
            }
            catch (Exception error) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(error, "Demo reset failed. The next scheduled reset will retry.");
            }
        }
    }
}
