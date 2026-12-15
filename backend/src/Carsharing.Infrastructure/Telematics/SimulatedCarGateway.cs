using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;

namespace Carsharing.Infrastructure.Telematics;

/// <summary>
/// In-memory stand-in for real telematics boxes. Cars are "installed" with <see cref="Place"/>
/// (on startup, from the database); a car it doesn't know about behaves like an offline box.
/// While a car's engine is enabled it drives around central Bishkek at ~30 km/h, using fuel and adding
/// to the odometer, so trips in the app look real. Replace with a Teltonika/MQTT gateway later.
/// </summary>
public class SimulatedCarGateway(TimeProvider clock) : ICarGateway
{
    private const double SpeedMetersPerSecond = 30 / 3.6;
    private const double MetersPerEnergyPercent = 4_000;
    /// <summary>Longest step simulated at once, so a long gap between reads doesn't teleport the car.</summary>
    private static readonly TimeSpan MaxStep = TimeSpan.FromMinutes(2);

    // Waypoints stay inside central Bishkek, so simulated trips can usually be finished.
    private const double MinLat = 42.835, MaxLat = 42.890, MinLng = 74.560, MaxLng = 74.640;

    private readonly object _sync = new();
    private readonly Dictionary<string, SimCar> _cars = new();
    private readonly Random _random = new(7);

    private sealed class SimCar
    {
        public required CarTelemetry State;
        public (double Lat, double Lng)? Waypoint;
        public double MetersSinceEnergyDrop;
        public double MetersSinceOdometerTick;
    }

    public void Place(string telematicsId, double latitude, double longitude, int energyLevel, int odometerKm,
        bool isLocked = true, bool isEngineEnabled = false)
    {
        lock (_sync)
        {
            _cars[telematicsId] = new SimCar
            {
                State = new CarTelemetry(telematicsId, latitude, longitude, energyLevel, odometerKm,
                    isLocked, isEngineEnabled, DoorsClosed: true, Timestamp: Now)
            };
        }
    }

    /// <summary>Simulates a box losing power or signal.</summary>
    public bool Remove(string telematicsId)
    {
        lock (_sync) return _cars.Remove(telematicsId);
    }

    /// <summary>Simulates the customer leaving a door open (locking then fails).</summary>
    public void SetDoorsClosed(string telematicsId, bool closed)
    {
        lock (_sync)
        {
            if (_cars.TryGetValue(telematicsId, out var car)) car.State = car.State with { DoorsClosed = closed };
        }
    }

    /// <summary>Moves a car instantly (tests, demos).</summary>
    public void MoveTo(string telematicsId, double latitude, double longitude)
    {
        lock (_sync)
        {
            if (_cars.TryGetValue(telematicsId, out var car))
                car.State = car.State with { Latitude = latitude, Longitude = longitude };
        }
    }

    public Task<CarCommandResult> SendCommandAsync(string telematicsId, CarCommand command, CancellationToken ct = default)
    {
        lock (_sync)
        {
            if (!_cars.TryGetValue(telematicsId, out var car))
                return Task.FromResult(new CarCommandResult(false, "The car is offline."));

            Advance(car);
            var current = car.State;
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

            car.State = updated;
            if (command == CarCommand.EnableEngine) car.Waypoint = null;
            return Task.FromResult(new CarCommandResult(true));
        }
    }

    /// <summary>Returns the car's state as if it had just reported in, or null when the car is offline.</summary>
    public Task<CarTelemetry?> GetTelemetryAsync(string telematicsId, CancellationToken ct = default)
    {
        lock (_sync)
        {
            if (!_cars.TryGetValue(telematicsId, out var car)) return Task.FromResult<CarTelemetry?>(null);
            Advance(car);
            return Task.FromResult<CarTelemetry?>(car.State);
        }
    }

    /// <summary>Brings the car up to "now": drives it if the engine is on.</summary>
    private void Advance(SimCar car)
    {
        var now = Now;
        var elapsed = now - car.State.Timestamp;
        if (elapsed > MaxStep) elapsed = MaxStep;

        if (car.State.IsEngineEnabled && car.State.EnergyLevel > 0 && elapsed > TimeSpan.Zero)
            Drive(car, SpeedMetersPerSecond * elapsed.TotalSeconds);

        car.State = car.State with { Timestamp = now };
    }

    private void Drive(SimCar car, double meters)
    {
        var s = car.State;
        var (lat, lng) = (s.Latitude, s.Longitude);
        var remaining = meters;

        for (var legs = 0; remaining > 0.5 && legs < 100; legs++)
        {
            car.Waypoint ??= NextWaypoint(lat, lng);
            var (wLat, wLng) = car.Waypoint.Value;
            var toWaypoint = Geo.DistanceMeters(lat, lng, wLat, wLng);

            if (toWaypoint <= remaining)
            {
                (lat, lng) = (wLat, wLng);
                remaining -= toWaypoint;
                car.Waypoint = null;
            }
            else
            {
                var f = remaining / toWaypoint;
                (lat, lng) = (lat + (wLat - lat) * f, lng + (wLng - lng) * f);
                remaining = 0;
            }
        }

        car.MetersSinceEnergyDrop += meters;
        car.MetersSinceOdometerTick += meters;
        var energyDrop = (int)(car.MetersSinceEnergyDrop / MetersPerEnergyPercent);
        var km = (int)(car.MetersSinceOdometerTick / 1000);
        car.MetersSinceEnergyDrop -= energyDrop * MetersPerEnergyPercent;
        car.MetersSinceOdometerTick -= km * 1000;

        car.State = s with
        {
            Latitude = lat,
            Longitude = lng,
            EnergyLevel = Math.Max(0, s.EnergyLevel - energyDrop),
            OdometerKm = s.OdometerKm + km
        };
    }

    /// <summary>A random point 300-1500 m away, kept inside central Bishkek.</summary>
    private (double, double) NextWaypoint(double lat, double lng)
    {
        var distance = 300 + _random.NextDouble() * 1_200;
        var bearing = _random.NextDouble() * 2 * Math.PI;
        var dLat = distance * Math.Cos(bearing) / 111_320;
        var dLng = distance * Math.Sin(bearing) / (111_320 * Math.Cos(lat * Math.PI / 180));
        return (Math.Clamp(lat + dLat, MinLat, MaxLat), Math.Clamp(lng + dLng, MinLng, MaxLng));
    }

    private DateTime Now => clock.GetUtcNow().UtcDateTime;
}
