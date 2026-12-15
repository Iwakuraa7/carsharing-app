using NetTopologySuite.Geometries;

namespace Carsharing.Domain.Zones;

/// <summary>Area on the map where rentals may be ended (or where parking is forbidden).</summary>
public class Zone
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ZoneType Type { get; set; }
    public Polygon Area { get; set; } = null!;
}

public enum ZoneType
{
    Operating,
    NoParking
}
