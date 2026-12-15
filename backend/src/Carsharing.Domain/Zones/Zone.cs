using NetTopologySuite.Geometries;

namespace Carsharing.Domain.Zones;

/// <summary>Area on the map where rentals may be ended (Operating) or where parking is forbidden (NoParking).</summary>
public class Zone
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public ZoneType Type { get; set; }

    /// <summary>WGS 84 polygon (X = longitude, Y = latitude).</summary>
    public Polygon Area { get; set; } = null!;
}

public enum ZoneType
{
    Operating,
    NoParking
}
