using System.Collections.Concurrent;
using Carsharing.Application.Abstractions;

namespace Carsharing.Infrastructure.Telematics;

/// <summary>
/// In-memory stand-in for real telematics boxes. Cars are "installed" with <see cref="Place"/>
/// (on startup, from the database); a car it doesn't know about behaves like an offline box.
/// Replace with a Teltonika/MQTT gateway later.
/// </summary>
public class SimulatedCarGateway(TimeProvider clock) : ICarGateway
{
    private readonly ConcurrentDictionary<string, CarTelemetry> _cars = new();

    public void Place(string telematicsId, double latitude, double longitude, int energyLevel, int odometerKm,
        bool isLocked = true, bool isEngineEnabled = false)
    {
        _cars[telematicsId] = new CarTelemetry(
            telematicsId, latitude, longitude, energyLevel, odometerKm,
            isLocked, isEngineEnabled, DoorsClosed: true, Timestamp: Now);
    }

    /// <summary>Simulates a box losing power or signal.</summary>
    public bool Remove(string telematicsId) => _cars.TryRemove(telematicsId, out _);

    public Task<CarCommandResult> SendCommandAsync(string telematicsId, CarCommand command, CancellationToken ct = default)
    {
        if (!_cars.TryGetValue(telematicsId, out var current))
            return Task.FromResult(new CarCommandResult(false, "The car is offline."));

        var updated = command switch
        {
            CarCommand.Unlock => current with { IsLocked = false },
            CarCommand.Lock when !current.DoorsClosed => null,
            CarCommand.Lock => current with { IsLocked = true },
            CarCommand.EnableEngine => current with { IsEngineEnabled = true },
            CarCommand.DisableEngine => current with { IsEngineEnabled = false },
            _ => null
        };

        if (updated is null)
            return Task.FromResult(new CarCommandResult(false, $"Command {command} rejected by car"));

        _cars[telematicsId] = updated;
        return Task.FromResult(new CarCommandResult(true));
    }

    /// <summary>Returns the car's state as if it had just reported in, or null when the car is offline.</summary>
    public Task<CarTelemetry?> GetTelemetryAsync(string telematicsId, CancellationToken ct = default) =>
        Task.FromResult(_cars.TryGetValue(telematicsId, out var car) ? car with { Timestamp = Now } : null);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
}
