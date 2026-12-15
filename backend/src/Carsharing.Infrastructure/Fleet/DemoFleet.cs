using Carsharing.Domain.Cars;
using Carsharing.Domain.Zones;
using NetTopologySuite.Geometries;

namespace Carsharing.Infrastructure.Fleet;

/// <summary>
/// Demo data for development and the project defence: an operating zone over central Bishkek,
/// two no-parking zones and 25 cars parked at well-known places. Coordinates are approximate.
/// </summary>
public static class DemoFleet
{
    private static readonly GeometryFactory Geo = new(new PrecisionModel(), 4326);

    public static List<Zone> Zones() =>
    [
        new()
        {
            Id = Guid.NewGuid(),
            Name = "Central Bishkek",
            Type = ZoneType.Operating,
            Area = Polygon(
                (42.895, 74.535), (42.900, 74.575), (42.898, 74.625), (42.890, 74.665), (42.860, 74.672),
                (42.825, 74.660), (42.815, 74.615), (42.818, 74.565), (42.835, 74.535), (42.865, 74.528))
        },
        new()
        {
            Id = Guid.NewGuid(),
            Name = "Ala-Too Square",
            Type = ZoneType.NoParking,
            Area = Polygon((42.8778, 74.6015), (42.8778, 74.6060), (42.8752, 74.6060), (42.8752, 74.6015))
        },
        new()
        {
            Id = Guid.NewGuid(),
            Name = "Osh Bazaar",
            Type = ZoneType.NoParking,
            Area = Polygon((42.8765, 74.5695), (42.8765, 74.5750), (42.8725, 74.5750), (42.8725, 74.5695))
        }
    ];

    private record Model(string Make, string Name, int Year, CarClass Class, bool Electric, int RangeKm);

    private static readonly Model[] Models =
    [
        new("Kia", "Rio", 2022, CarClass.Economy, false, 550),
        new("Hyundai", "Accent", 2021, CarClass.Economy, false, 560),
        new("Chevrolet", "Cobalt", 2023, CarClass.Economy, false, 520),
        new("Volkswagen", "Polo", 2022, CarClass.Economy, false, 600),
        new("Toyota", "Camry", 2022, CarClass.Comfort, false, 700),
        new("Hyundai", "Sonata", 2021, CarClass.Comfort, false, 680),
        new("Kia", "K5", 2022, CarClass.Comfort, false, 650),
        new("BYD", "Dolphin", 2024, CarClass.Electric, true, 420),
        new("Zeekr", "001", 2024, CarClass.Electric, true, 550)
    ];

    private static readonly string[] Colors = ["White", "Black", "Silver", "Grey", "Blue", "Red"];

    private static readonly (double Lat, double Lng)[] Spots =
    [
        (42.8763, 74.6122), // TSUM
        (42.8752, 74.5904), // Bishkek Park
        (42.8551, 74.5866), // Asia Mall
        (42.8573, 74.6091), // Vefa Center
        (42.8743, 74.6194), // Dordoi Plaza
        (42.8790, 74.5735), // near Osh Bazaar
        (42.8795, 74.6050), // Panfilov Park
        (42.8735, 74.5950), // Philharmonia
        (42.8700, 74.6075), // Erkindik Boulevard
        (42.8670, 74.5920), // Kyrgyz National University
        (42.8635, 74.6055), // Bishkek-2 railway station
        (42.8890, 74.6220), // Karagachevaya Grove
        (42.8300, 74.5880), // Jal
        (42.8580, 74.6450), // Tunguch
        (42.8460, 74.6030), // Ataturk Park
        (42.8420, 74.5880), // 7th microdistrict
        (42.8775, 74.5500), // Western bus station
        (42.8840, 74.6550), // Eastern bus station
        (42.8690, 74.6130), // Moskovskaya / Sovetskaya
        (42.8550, 74.6400), // Botanical Garden
        (42.8350, 74.6100), // Yug-2
        (42.8500, 74.6550), // Vostok-5
        (42.8880, 74.6350), // Alamedin market
        (42.8640, 74.5650), // Kudaibergen
        (42.8890, 74.5850)  // Jibek Jolu
    ];

    public static List<Car> Cars()
    {
        var random = new Random(42); // same fleet every time
        var cars = new List<Car>();

        for (var i = 0; i < Spots.Length; i++)
        {
            var model = Models[i % Models.Length];
            var (lat, lng) = Spots[i];

            cars.Add(new Car
            {
                Id = Guid.NewGuid(),
                PlateNumber = $"01KG{random.Next(100, 999)}{RandomLetters(random)}",
                Make = model.Make,
                Model = model.Name,
                Year = model.Year,
                Color = Colors[random.Next(Colors.Length)],
                Class = model.Class,
                IsElectric = model.Electric,
                FullRangeKm = model.RangeKm,
                TelematicsId = $"SIM-{i + 1:000}",
                // Two cars start in service mode so the admin panel has something to show.
                Status = i is 5 or 17 ? CarStatus.Service : CarStatus.Available,
                Location = Car.GeoPoint(lat, lng),
                EnergyLevel = random.Next(20, 101),
                OdometerKm = random.Next(8_000, 90_000)
            });
        }

        return cars;
    }

    private static string RandomLetters(Random random) =>
        new(Enumerable.Range(0, 3).Select(_ => (char)('A' + random.Next(26))).ToArray());

    private static Polygon Polygon(params (double Lat, double Lng)[] points)
    {
        var ring = points.Append(points[0]).Select(p => new Coordinate(p.Lng, p.Lat)).ToArray();
        var polygon = Geo.CreatePolygon(ring);
        // PostGIS geography expects counter-clockwise outer rings for a "small" polygon.
        return polygon.Shell.IsCCW ? polygon : (Polygon)polygon.Reverse();
    }
}
