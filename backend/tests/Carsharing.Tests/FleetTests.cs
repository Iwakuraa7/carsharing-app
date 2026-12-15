using Carsharing.Application.Abstractions;
using Carsharing.Application.Features.Cars;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Common;
using Carsharing.Domain.Zones;
using Carsharing.Infrastructure.Fleet;
using Carsharing.Infrastructure.Telematics;
using Microsoft.Extensions.Time.Testing;

namespace Carsharing.Tests;

public class FleetTests
{
    private static Car NewCar(CarStatus status = CarStatus.Available) => new()
    {
        Id = Guid.NewGuid(),
        PlateNumber = "01KG123ABC",
        TelematicsId = "SIM-T",
        FullRangeKm = 600,
        EnergyLevel = 50,
        Status = status,
        Location = Car.GeoPoint(42.87, 74.60)
    };

    [Fact]
    public void Estimated_range_follows_energy_level()
    {
        var car = NewCar();
        Assert.Equal(300, car.EstimatedRangeKm);

        car.EnergyLevel = 0;
        Assert.Equal(0, car.EstimatedRangeKm);
    }

    [Fact]
    public void Service_mode_hides_and_restores_an_available_car()
    {
        var car = NewCar();

        car.SetServiceMode(true);
        Assert.Equal(CarStatus.Service, car.Status);

        car.SetServiceMode(false);
        Assert.Equal(CarStatus.Available, car.Status);
    }

    [Theory]
    [InlineData(CarStatus.Reserved)]
    [InlineData(CarStatus.InRental)]
    public void Cannot_take_a_car_from_a_customer_into_service(CarStatus status)
    {
        var car = NewCar(status);
        Assert.Throws<DomainException>(() => car.SetServiceMode(true));
        Assert.Equal(status, car.Status);
    }

    [Fact]
    public void Leaving_service_mode_does_not_revive_an_offline_car()
    {
        var car = NewCar(CarStatus.Offline);
        car.SetServiceMode(false);
        Assert.Equal(CarStatus.Offline, car.Status);
    }

    [Fact]
    public void Silent_car_goes_offline_and_comes_back_when_it_reports()
    {
        var car = NewCar();

        car.MarkOffline();
        Assert.Equal(CarStatus.Offline, car.Status);

        var now = new DateTime(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);
        car.ApplyTelemetry(42.88, 74.61, 140, 12_345, isLocked: false, isEngineEnabled: true, now);

        Assert.Equal(CarStatus.Available, car.Status);
        Assert.Equal(42.88, car.Latitude);
        Assert.Equal(74.61, car.Longitude);
        Assert.Equal(100, car.EnergyLevel); // clamped
        Assert.False(car.IsLocked);
        Assert.Equal(now, car.LastSeenAt);
    }

    [Fact]
    public void A_car_in_service_stays_in_service_when_offline_or_reporting()
    {
        var car = NewCar(CarStatus.Service);

        car.MarkOffline();
        Assert.Equal(CarStatus.Service, car.Status);

        car.ApplyTelemetry(42.88, 74.61, 80, 1, true, false, DateTime.UtcNow);
        Assert.Equal(CarStatus.Service, car.Status);
    }

    [Fact]
    public void Demo_fleet_is_parked_inside_the_operating_zone_and_outside_no_parking_zones()
    {
        var zones = DemoFleet.Zones();
        var cars = DemoFleet.Cars();

        Assert.All(zones, z => Assert.True(z.Area.IsValid, $"{z.Name} polygon is invalid"));
        var operating = Assert.Single(zones, z => z.Type == ZoneType.Operating);
        var noParking = zones.Where(z => z.Type == ZoneType.NoParking).ToList();

        Assert.Equal(25, cars.Count);
        Assert.Equal(cars.Count, cars.Select(c => c.PlateNumber).Distinct().Count());
        Assert.Equal(cars.Count, cars.Select(c => c.TelematicsId).Distinct().Count());
        Assert.All(cars, c =>
        {
            Assert.True(operating.Area.Contains(c.Location), $"{c.PlateNumber} is outside the operating zone");
            Assert.DoesNotContain(noParking, z => z.Area.Contains(c.Location));
        });
    }

    [Fact]
    public void Demo_fleet_is_the_same_every_time()
    {
        var first = DemoFleet.Cars().Select(c => (c.PlateNumber, c.EnergyLevel));
        var second = DemoFleet.Cars().Select(c => (c.PlateNumber, c.EnergyLevel));
        Assert.Equal(first, second);
    }

    [Fact]
    public void Zone_outline_is_closed_and_in_geojson_order()
    {
        var zone = DemoFleet.Zones().First(z => z.Type == ZoneType.Operating);
        var dto = ZoneDto.From(zone);

        Assert.Equal(dto.Outline[0], dto.Outline[^1]);
        Assert.All(dto.Outline, p =>
        {
            Assert.InRange(p[0], 74.4, 74.8);  // longitude first
            Assert.InRange(p[1], 42.7, 42.95); // then latitude
        });
    }

    [Fact]
    public async Task Simulator_executes_commands_and_reports_unknown_cars_as_offline()
    {
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
        var gateway = new SimulatedCarGateway(clock);
        gateway.Place("SIM-1", 42.87, 74.60, 70, 1000);

        Assert.True((await gateway.SendCommandAsync("SIM-1", CarCommand.Unlock)).Success);
        Assert.True((await gateway.SendCommandAsync("SIM-1", CarCommand.EnableEngine)).Success);

        clock.Advance(TimeSpan.FromMinutes(1));
        var telemetry = await gateway.GetTelemetryAsync("SIM-1");
        Assert.NotNull(telemetry);
        Assert.False(telemetry.IsLocked);
        Assert.True(telemetry.IsEngineEnabled);
        Assert.Equal(clock.GetUtcNow().UtcDateTime, telemetry.Timestamp);

        Assert.Null(await gateway.GetTelemetryAsync("SIM-404"));
        Assert.False((await gateway.SendCommandAsync("SIM-404", CarCommand.Unlock)).Success);

        gateway.Remove("SIM-1");
        Assert.Null(await gateway.GetTelemetryAsync("SIM-1"));
    }
}
