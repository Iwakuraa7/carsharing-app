using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Common.Settings;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Zones;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Carsharing.Application.Features.Cars;

/// <summary>What a customer sees on the map: no telematics details, no cars that aren't free.</summary>
public record CarDto(
    Guid Id,
    string PlateNumber,
    string Make,
    string Model,
    int Year,
    string Color,
    CarClass Class,
    bool IsElectric,
    int EnergyLevel,
    int EstimatedRangeKm,
    double Latitude,
    double Longitude,
    int? DistanceMeters,
    long DrivingRateTyiynPerMinute,
    long ParkingRateTyiynPerMinute)
{
    public static CarDto From(Car car, Tariff tariff, double? distanceMeters = null) => new(
        car.Id, car.PlateNumber, car.Make, car.Model, car.Year, car.Color, car.Class, car.IsElectric,
        car.EnergyLevel, car.EstimatedRangeKm, car.Latitude, car.Longitude,
        distanceMeters is null ? null : (int)Math.Round(distanceMeters.Value),
        tariff.DrivingRateTyiynPerMinute, tariff.ParkingRateTyiynPerMinute);
}

/// <summary>Polygon outline as [longitude, latitude] pairs (GeoJSON order), first point repeated at the end.</summary>
public record ZoneDto(Guid Id, string Name, ZoneType Type, double[][] Outline)
{
    public static ZoneDto From(Zone zone) => new(zone.Id, zone.Name, zone.Type,
        zone.Area.Shell.Coordinates.Select(c => new[] { c.X, c.Y }).ToArray());
}

/// <summary>Available cars within <see cref="RadiusMeters"/> of a point, nearest first.</summary>
public record GetNearbyCarsQuery(double Latitude, double Longitude, int RadiusMeters = 5_000) : IRequest<List<CarDto>>;

public class GetNearbyCarsValidator : AbstractValidator<GetNearbyCarsQuery>
{
    public const int MaxRadiusMeters = 30_000;

    public GetNearbyCarsValidator()
    {
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180);
        RuleFor(x => x.RadiusMeters).InclusiveBetween(100, MaxRadiusMeters);
    }
}

public class GetNearbyCarsHandler(IApplicationDbContext db, IOptions<RentalSettings> settings) : IRequestHandler<GetNearbyCarsQuery, List<CarDto>>
{
    public const int MaxResults = 200;

    public async Task<List<CarDto>> Handle(GetNearbyCarsQuery request, CancellationToken ct)
    {
        var here = Car.GeoPoint(request.Latitude, request.Longitude);

        // On a geography column these become ST_DWithin / ST_Distance in metres and use the GiST index.
        var rows = await db.Cars.AsNoTracking()
            .Where(c => c.Status == CarStatus.Available && c.Location.IsWithinDistance(here, request.RadiusMeters))
            .OrderBy(c => c.Location.Distance(here))
            .Take(MaxResults)
            .Select(c => new { Car = c, Distance = c.Location.Distance(here) })
            .ToListAsync(ct);

        return rows.Select(r => CarDto.From(r.Car, settings.Value.TariffFor(r.Car.Class), r.Distance)).ToList();
    }
}

public record GetCarQuery(Guid Id) : IRequest<CarDto>;

public class GetCarHandler(IApplicationDbContext db, IOptions<RentalSettings> settings) : IRequestHandler<GetCarQuery, CarDto>
{
    public async Task<CarDto> Handle(GetCarQuery request, CancellationToken ct)
    {
        var car = await db.Cars.AsNoTracking().FirstOrDefaultAsync(c => c.Id == request.Id, ct);
        // A car that's taken or in service is "gone" from the customer's point of view.
        if (car is null || car.Status != CarStatus.Available)
            throw new NotFoundException("This car is no longer available.");
        return CarDto.From(car, settings.Value.TariffFor(car.Class));
    }
}

public record GetZonesQuery : IRequest<List<ZoneDto>>;

public class GetZonesHandler(IApplicationDbContext db) : IRequestHandler<GetZonesQuery, List<ZoneDto>>
{
    public async Task<List<ZoneDto>> Handle(GetZonesQuery request, CancellationToken ct)
    {
        var zones = await db.Zones.AsNoTracking().OrderBy(z => z.Type != ZoneType.Operating).ThenBy(z => z.Name).ToListAsync(ct);
        return zones.Select(ZoneDto.From).ToList();
    }
}
