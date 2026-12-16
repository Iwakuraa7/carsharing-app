using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Rentals;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Carsharing.Infrastructure.Fleet;

/// <summary>
/// Every 15 seconds: cancels reservations whose free time ran out (putting those cars back on the map), warns
/// customers a few minutes before that happens, and
/// finishes payments for ended rentals that couldn't be settled at once (bank timeout, API restart).
/// </summary>
public class ReservationExpiryService(IServiceScopeFactory scopes, ILogger<ReservationExpiryService> logger)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                using var scope = scopes.CreateScope();
                var expired = await scope.ServiceProvider.GetRequiredService<ISender>()
                    .Send(new ExpireReservationsCommand(), stoppingToken);
                if (expired > 0) logger.LogInformation("Expired {Count} reservation(s)", expired);

                using var reminderScope = scopes.CreateScope();
                var reminded = await reminderScope.ServiceProvider.GetRequiredService<ISender>()
                    .Send(new RemindExpiringReservationsCommand(), stoppingToken);
                if (reminded > 0) logger.LogInformation("Reminded {Count} customer(s) their reservation ends soon", reminded);

                using var paymentScope = scopes.CreateScope(); // a fresh DbContext
                var settled = await paymentScope.ServiceProvider.GetRequiredService<ISender>()
                    .Send(new SettlePendingPaymentsCommand(), stoppingToken);
                if (settled > 0) logger.LogInformation("Settled {Count} pending payment(s)", settled);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reservation expiry failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
