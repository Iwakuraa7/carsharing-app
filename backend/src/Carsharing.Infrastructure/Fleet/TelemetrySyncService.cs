using Carsharing.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Carsharing.Infrastructure.Fleet;

public class FleetSettings
{
    public const string SectionName = "Fleet";

    /// <summary>Seed the demo zones and cars into an empty database on startup.</summary>
    public bool SeedDemoFleet { get; set; }

    /// <summary>Also seed weeks of past trips by demo customers (development), for the reports. Runs once.</summary>
    public bool SeedDemoHistory { get; set; }

    public int DemoHistoryDays { get; set; } = 45;

    public int TelemetrySyncSeconds { get; set; } = 5;
}

/// <summary>
/// Copies the latest telematics state (position, fuel, locks) of every car into the database,
/// so map queries are plain PostGIS queries and never wait on the cars themselves.
/// </summary>
public class TelemetrySyncService(
    IServiceScopeFactory scopes,
    ICarGateway gateway,
    IOptions<FleetSettings> options,
    ILogger<TelemetrySyncService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(1, options.Value.TelemetrySyncSeconds)));
        do
        {
            try
            {
                await SyncOnceAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Telemetry sync failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    public async Task SyncOnceAsync(CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        var cars = await db.Cars.ToListAsync(ct);
        foreach (var car in cars)
        {
            var telemetry = await gateway.GetTelemetryAsync(car.TelematicsId, ct);
            if (telemetry is null)
            {
                car.MarkOffline();
                continue;
            }

            car.ApplyTelemetry(telemetry.Latitude, telemetry.Longitude, telemetry.EnergyLevel,
                telemetry.OdometerKm, telemetry.IsLocked, telemetry.IsEngineEnabled, telemetry.Timestamp);
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            // A customer or operator changed a car's status while we were syncing. Their change wins;
            // the positions are written again on the next round, 5 seconds from now.
            logger.LogDebug("Telemetry sync skipped a round because a car's status changed");
        }
    }
}
