using Carsharing.Application.Features.Rentals;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Carsharing.Infrastructure.Fleet;

/// <summary>Every 15 seconds, cancels reservations whose free time ran out and puts those cars back on the map.</summary>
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
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Reservation expiry failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
