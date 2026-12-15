using System.Collections.Concurrent;
using Carsharing.Application.Abstractions;

namespace Carsharing.Infrastructure.Telematics;

/// <summary>
/// In-memory stand-in for real telematics boxes. Each car is created on first use,
/// parked somewhere in central Bishkek. Replace with a Teltonika/MQTT gateway later.
/// </summary>
public class SimulatedCarGateway : ICarGateway
{
    private static readonly (double Lat, double Lon) BishkekCenter = (42.8746, 74.5698);

    private readonly ConcurrentDictionary<string, CarTelemetry> _cars = new();

    public Task<CarCommandResult> SendCommandAsync(string telematicsId, CarCommand command, CancellationToken ct = default)
    {
        var current = GetOrCreate(telematicsId);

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

        _cars[telematicsId] = updated with { Timestamp = DateTime.UtcNow };
        return Task.FromResult(new CarCommandResult(true));
    }

    public Task<CarTelemetry?> GetTelemetryAsync(string telematicsId, CancellationToken ct = default)
        => Task.FromResult<CarTelemetry?>(GetOrCreate(telematicsId));

    private CarTelemetry GetOrCreate(string telematicsId) =>
        _cars.GetOrAdd(telematicsId, id =>
        {
            // string.GetHashCode() changes every run, so derive a stable seed to keep cars in place across restarts.
            var rnd = new Random(id.Aggregate(17, (hash, ch) => unchecked(hash * 31 + ch)));
            return new CarTelemetry(
                TelematicsId: id,
                Latitude: BishkekCenter.Lat + (rnd.NextDouble() - 0.5) * 0.06,
                Longitude: BishkekCenter.Lon + (rnd.NextDouble() - 0.5) * 0.08,
                EnergyLevel: rnd.Next(40, 100),
                OdometerKm: rnd.Next(5_000, 80_000),
                IsLocked: true,
                IsEngineEnabled: false,
                DoorsClosed: true,
                Timestamp: DateTime.UtcNow);
        });
}
