using Carsharing.Domain.Common;
using NetTopologySuite.Geometries;

namespace Carsharing.Domain.Cars;

public class Car
{
    public Guid Id { get; set; }

    /// <summary>Kyrgyz plate without spaces, e.g. "01KG482ABK".</summary>
    public string PlateNumber { get; set; } = string.Empty;
    public string Make { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public int Year { get; set; }
    public string Color { get; set; } = string.Empty;
    public CarClass Class { get; set; }
    public bool IsElectric { get; set; }

    /// <summary>Range on a full tank / full battery, used to estimate the remaining range.</summary>
    public int FullRangeKm { get; set; }

    /// <summary>Identifier of the telematics unit (IMEI) or the simulator id.</summary>
    public string TelematicsId { get; set; } = string.Empty;

    public CarStatus Status { get; set; } = CarStatus.Available;

    /// <summary>WGS 84 point: X = longitude, Y = latitude.</summary>
    public Point Location { get; set; } = null!;

    /// <summary>Fuel or battery level, 0-100.</summary>
    public int EnergyLevel { get; set; }
    public int OdometerKm { get; set; }
    public bool IsLocked { get; set; } = true;
    public bool IsEngineEnabled { get; set; }

    /// <summary>When the telematics unit last reported in.</summary>
    public DateTime? LastSeenAt { get; set; }

    public double Latitude => Location.Y;
    public double Longitude => Location.X;

    public int EstimatedRangeKm => FullRangeKm * Math.Clamp(EnergyLevel, 0, 100) / 100;

    /// <summary>Takes a car off the map for cleaning, repairs or refuelling (or puts it back).</summary>
    public void SetServiceMode(bool inService)
    {
        if (Status is CarStatus.Reserved or CarStatus.InRental)
            throw new DomainException("The car is being used by a customer right now.");

        if (inService)
            Status = CarStatus.Service;
        else if (Status == CarStatus.Service)
            Status = CarStatus.Available;
    }

    /// <summary>Applies a fresh telematics report. An offline car that reports in again becomes available.</summary>
    public void ApplyTelemetry(double latitude, double longitude, int energyLevel, int odometerKm,
        bool isLocked, bool isEngineEnabled, DateTime reportedAt)
    {
        Location = GeoPoint(latitude, longitude);
        EnergyLevel = Math.Clamp(energyLevel, 0, 100);
        OdometerKm = odometerKm;
        IsLocked = isLocked;
        IsEngineEnabled = isEngineEnabled;
        LastSeenAt = reportedAt;

        if (Status == CarStatus.Offline) Status = CarStatus.Available;
    }

    /// <summary>The telematics unit stopped answering: hide the car from customers until it's back.</summary>
    public void MarkOffline()
    {
        if (Status == CarStatus.Available) Status = CarStatus.Offline;
    }

    public static Point GeoPoint(double latitude, double longitude) =>
        new(longitude, latitude) { SRID = 4326 };
}

public enum CarStatus
{
    Available,
    Reserved,
    InRental,
    Service,
    Offline
}

public enum CarClass
{
    Economy,
    Comfort,
    Electric
}
