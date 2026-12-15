namespace Carsharing.Application.Abstractions;

/// <summary>
/// The only way the backend talks to a car. Today it is backed by a simulator;
/// later a Teltonika/MQTT implementation can replace it without touching business logic.
/// </summary>
public interface ICarGateway
{
    Task<CarCommandResult> SendCommandAsync(string telematicsId, CarCommand command, CancellationToken ct = default);
    Task<CarTelemetry?> GetTelemetryAsync(string telematicsId, CancellationToken ct = default);
}

public enum CarCommand
{
    Unlock,
    Lock,
    EnableEngine,
    DisableEngine
}

public record CarCommandResult(bool Success, string? Error = null);

public record CarTelemetry(
    string TelematicsId,
    double Latitude,
    double Longitude,
    int EnergyLevel,
    int OdometerKm,
    bool IsLocked,
    bool IsEngineEnabled,
    bool DoorsClosed,
    DateTime Timestamp);
