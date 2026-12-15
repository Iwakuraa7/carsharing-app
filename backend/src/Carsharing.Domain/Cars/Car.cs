using NetTopologySuite.Geometries;

namespace Carsharing.Domain.Cars;

public class Car
{
    public Guid Id { get; set; }
    public string PlateNumber { get; set; } = string.Empty;
    public string Make { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public bool IsElectric { get; set; }

    /// <summary>Identifier of the telematics unit (IMEI) or the simulator id.</summary>
    public string TelematicsId { get; set; } = string.Empty;

    public CarStatus Status { get; set; } = CarStatus.Available;
    public Point Location { get; set; } = null!;

    /// <summary>Fuel or battery level, 0-100.</summary>
    public int EnergyLevel { get; set; }
    public int OdometerKm { get; set; }
    public bool IsLocked { get; set; } = true;
    public bool IsEngineEnabled { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public enum CarStatus
{
    Available,
    Reserved,
    InRental,
    Service,
    Offline
}
