using Carsharing.Domain.Cars;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;

namespace Carsharing.Application.Features.Live;

/// <summary>
/// Names and payloads of the SignalR events on /hubs/fleet. They are hints, not the data itself: apps reload
/// the affected screens through the normal API, except for car positions, which are sent in full.
/// </summary>
public static class LiveEvents
{
    /// <summary><see cref="RentalChanged"/> to the customer and to operators.</summary>
    public const string RentalChanged = "rentalChanged";

    /// <summary><see cref="RentalCarMoved"/> to the customer driving the car.</summary>
    public const string RentalCarMoved = "rentalCarMoved";

    /// <summary><see cref="CarStatusChanged"/> to everyone: a car appeared on or left the customer map.</summary>
    public const string CarStatusChanged = "carStatusChanged";

    /// <summary>A list of <see cref="CarLive"/> to operators: positions and states after each telemetry round.</summary>
    public const string CarsChanged = "carsChanged";

    /// <summary><see cref="AccountChanged"/> to the customer and to operators: documents reviewed, account blocked or unblocked.</summary>
    public const string AccountChanged = "accountChanged";

    /// <summary><see cref="FineChanged"/> to the customer and to operators: issued, paid or cancelled.</summary>
    public const string FineChanged = "fineChanged";

    /// <summary><see cref="DamageChanged"/> to operators: a new damage report, or a decision on one.</summary>
    public const string DamageChanged = "damageChanged";
}

public record RentalChanged(Guid RentalId, Guid UserId, Guid CarId, RentalStatus Status, PaymentStatus PaymentStatus);

public record RentalCarMoved(Guid RentalId, Guid CarId, double Latitude, double Longitude, int EnergyLevel, int EstimatedRangeKm);

public record CarStatusChanged(Guid CarId, CarStatus Status);

/// <summary>The live part of a car (the admin panel merges it into the fleet list it already has).</summary>
public record CarLive(
    Guid Id,
    CarStatus Status,
    double Latitude,
    double Longitude,
    int EnergyLevel,
    int EstimatedRangeKm,
    int OdometerKm,
    bool IsLocked,
    bool IsEngineEnabled,
    DateTime? LastSeenAt)
{
    public static CarLive From(Car c) => new(c.Id, c.Status, c.Latitude, c.Longitude, c.EnergyLevel,
        c.EstimatedRangeKm, c.OdometerKm, c.IsLocked, c.IsEngineEnabled, c.LastSeenAt);
}

public record FineChanged(Guid FineId, Guid UserId, FineStatus Status);

public record DamageChanged(Guid ReportId, Guid CarId, DamageStatus Status);

public record AccountChanged(Guid UserId, VerificationStatus VerificationStatus, bool IsBlocked = false);
