using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Zones;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Carsharing.Application.Features.Rentals;

/// <summary>Shared steps of the rental commands: loading, talking to the car, checking where it's parked.</summary>
public class RentalOperations(IApplicationDbContext db, ICarGateway gateway, TimeProvider clock)
{
    public DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<(Rental Rental, Car Car)> LoadOwnActiveAsync(Guid rentalId, Guid userId, CancellationToken ct)
    {
        var rental = await db.Rentals.FirstOrDefaultAsync(r => r.Id == rentalId && r.UserId == userId, ct)
                     ?? throw new NotFoundException("Rental not found.");
        if (!rental.IsActive) throw new ConflictException("This rental has already ended.");
        return (rental, await LoadCarAsync(rental.CarId, ct));
    }

    public async Task<Car> LoadCarAsync(Guid carId, CancellationToken ct) =>
        await db.Cars.FirstOrDefaultAsync(c => c.Id == carId, ct) ?? throw new NotFoundException("Car not found.");

    /// <summary>
    /// Sends commands one by one and stops at the first refusal. Callers order them so that the step most
    /// likely to be refused (locking, which fails with an open door) goes first and nothing is left half-done.
    /// </summary>
    public async Task SendAsync(Car car, params CarCommand[] commands)
    {
        foreach (var command in commands)
        {
            var result = await gateway.SendCommandAsync(car.TelematicsId, command);
            if (result.Success) continue;

            throw new ConflictException(command == CarCommand.Lock
                ? "The car can't be locked. Close all doors and the boot, then try again."
                : "The car didn't respond. Move to a spot with better signal and try again.");
        }
    }

    /// <summary>Pulls the car's latest state (position, odometer, doors) before an important decision.</summary>
    public async Task<CarTelemetry?> RefreshAsync(Car car, CancellationToken ct)
    {
        var telemetry = await gateway.GetTelemetryAsync(car.TelematicsId, ct);
        if (telemetry is not null)
            car.ApplyTelemetry(telemetry.Latitude, telemetry.Longitude, telemetry.EnergyLevel, telemetry.OdometerKm,
                telemetry.IsLocked, telemetry.IsEngineEnabled, telemetry.Timestamp);
        return telemetry;
    }

    /// <summary>A trip may end only inside the operating zone and outside every no-parking zone.</summary>
    public async Task EnsureParkingAllowedAsync(Point location, CancellationToken ct)
    {
        var inside = await db.Zones.AnyAsync(z => z.Type == ZoneType.Operating && z.Area.Covers(location), ct);
        if (!inside)
            throw new ConflictException("The car is outside the service area. Drive into the zone shown on the map to finish.");

        var noParking = await db.Zones
            .Where(z => z.Type == ZoneType.NoParking && z.Area.Intersects(location))
            .Select(z => z.Name)
            .FirstOrDefaultAsync(ct);
        if (noParking is not null)
            throw new ConflictException($"Parking is not allowed here ({noParking}). Move the car a little and try again.");
    }

    /// <summary>Saves, turning a lost race (someone else changed the car or rental first) into a 409.</summary>
    public async Task SaveAsync(string conflictMessage, CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex is DbUpdateConcurrencyException || IsUniqueViolation(ex))
        {
            throw new ConflictException(conflictMessage);
        }
    }

    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException?.GetType().GetProperty("SqlState")?.GetValue(ex.InnerException) as string == "23505";
}
