using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Settings;
using Carsharing.Infrastructure.Persistence;
using Carsharing.Infrastructure.Telematics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Carsharing.Infrastructure.Fleet;

/// <summary>
/// Runs once before the API starts taking requests:
/// 1. applies migrations (if Database:MigrateOnStartup),
/// 2. seeds the demo fleet into an empty database (if Fleet:SeedDemoFleet),
/// 3. seeds past trips by demo customers once (if Fleet:SeedDemoHistory), for the reports,
/// 4. "installs" every car into the simulator so it reports telemetry.
/// </summary>
public class FleetStartupService(
    IServiceScopeFactory scopes,
    ICarGateway gateway,
    IConfiguration configuration,
    IOptions<FleetSettings> options,
    IOptions<RentalSettings> rentalSettings,
    TimeProvider clock,
    ILogger<FleetStartupService> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
            await db.Database.MigrateAsync(ct);

        if (options.Value.SeedDemoFleet)
        {
            if (!await db.Zones.AnyAsync(ct)) db.Zones.AddRange(DemoFleet.Zones());
            if (!await db.Cars.AnyAsync(ct))
            {
                db.Cars.AddRange(DemoFleet.Cars());
                logger.LogInformation("Seeded the demo fleet");
            }
            await db.SaveChangesAsync(ct);
        }

        if (options.Value.SeedDemoHistory)
        {
            try
            {
                var seeded = await DemoHistory.SeedAsync(db, rentalSettings.Value, clock.GetUtcNow().UtcDateTime,
                    options.Value.DemoHistoryDays, ct);
                if (seeded > 0) logger.LogInformation("Seeded {Count} past rentals by demo customers", seeded);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // Demo data only: the app works without it.
                logger.LogWarning(ex, "Could not seed the demo history");
            }
        }

        if (gateway is SimulatedCarGateway simulator)
        {
            var cars = await db.Cars.AsNoTracking().ToListAsync(ct);
            foreach (var car in cars)
                simulator.Place(car.TelematicsId, car.Latitude, car.Longitude, car.EnergyLevel, car.OdometerKm,
                    car.IsLocked, car.IsEngineEnabled);
            logger.LogInformation("Car simulator started with {Count} cars", cars.Count);
        }
    }

    public Task StopAsync(CancellationToken ct) => Task.CompletedTask;
}
