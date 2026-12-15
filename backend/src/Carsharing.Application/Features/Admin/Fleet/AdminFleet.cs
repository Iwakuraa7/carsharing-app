using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Rentals;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Fleet;

/// <summary>Everything an operator needs about a car, including the telematics state.</summary>
public record AdminCarDto(
    Guid Id,
    string PlateNumber,
    string Make,
    string Model,
    int Year,
    string Color,
    CarClass Class,
    bool IsElectric,
    CarStatus Status,
    string TelematicsId,
    int EnergyLevel,
    int EstimatedRangeKm,
    int OdometerKm,
    bool IsLocked,
    bool IsEngineEnabled,
    double Latitude,
    double Longitude,
    DateTime? LastSeenAt,
    ActiveRentalInfo? ActiveRental)
{
    public static AdminCarDto From(Car c, ActiveRentalInfo? rental = null) => new(
        c.Id, c.PlateNumber, c.Make, c.Model, c.Year, c.Color, c.Class, c.IsElectric, c.Status, c.TelematicsId,
        c.EnergyLevel, c.EstimatedRangeKm, c.OdometerKm, c.IsLocked, c.IsEngineEnabled,
        c.Latitude, c.Longitude, c.LastSeenAt, rental);
}

/// <summary>The whole fleet (a city fleet is hundreds of cars, so no paging), optionally filtered by status.</summary>
public record GetFleetQuery(CarStatus? Status) : IRequest<List<AdminCarDto>>;

public class GetFleetHandler(IApplicationDbContext db) : IRequestHandler<GetFleetQuery, List<AdminCarDto>>
{
    public async Task<List<AdminCarDto>> Handle(GetFleetQuery request, CancellationToken ct)
    {
        var query = db.Cars.AsNoTracking();
        if (request.Status is { } status) query = query.Where(c => c.Status == status);

        var cars = await query.OrderBy(c => c.PlateNumber).ToListAsync(ct);
        var rentals = await db.ActiveRentalsByCarAsync(null, ct);
        return cars.Select(c => AdminCarDto.From(c, rentals.GetValueOrDefault(c.Id))).ToList();
    }
}

public record GetFleetCarQuery(Guid Id) : IRequest<AdminCarDto>;

public class GetFleetCarHandler(IApplicationDbContext db) : IRequestHandler<GetFleetCarQuery, AdminCarDto>
{
    public async Task<AdminCarDto> Handle(GetFleetCarQuery request, CancellationToken ct) =>
        AdminCarDto.From(await db.LoadCarAsync(request.Id, ct), (await db.ActiveRentalsByCarAsync(request.Id, ct)).GetValueOrDefault(request.Id));
}

/// <summary>Takes a car off the customer map (cleaning, repairs, refuelling) or returns it.</summary>
public record SetServiceModeCommand(Guid Id, bool InService) : IRequest<AdminCarDto>;

public class SetServiceModeHandler(IApplicationDbContext db) : IRequestHandler<SetServiceModeCommand, AdminCarDto>
{
    public async Task<AdminCarDto> Handle(SetServiceModeCommand request, CancellationToken ct)
    {
        var car = await db.LoadCarAsync(request.Id, ct);
        car.SetServiceMode(request.InService);
        await db.SaveChangesAsync(ct);
        return AdminCarDto.From(car);
    }
}

/// <summary>Lock/unlock/immobilise a car remotely, e.g. to let a cleaner in. Only for cars not rented by a customer.</summary>
public record SendCarCommand(Guid Id, CarCommand Command) : IRequest<AdminCarDto>;

public class SendCarCommandHandler(IApplicationDbContext db, ICarGateway gateway) : IRequestHandler<SendCarCommand, AdminCarDto>
{
    public async Task<AdminCarDto> Handle(SendCarCommand request, CancellationToken ct)
    {
        var car = await db.LoadCarAsync(request.Id, ct);
        if (car.Status is CarStatus.Reserved or CarStatus.InRental)
            throw new ConflictException("The car is being used by a customer right now.");

        var result = await gateway.SendCommandAsync(car.TelematicsId, request.Command, ct);
        if (!result.Success)
            throw new ConflictException(result.Error ?? "The car did not accept the command.");

        // Don't wait for the next telemetry sync: show the new state right away.
        var telemetry = await gateway.GetTelemetryAsync(car.TelematicsId, ct);
        if (telemetry is not null)
        {
            car.ApplyTelemetry(telemetry.Latitude, telemetry.Longitude, telemetry.EnergyLevel, telemetry.OdometerKm,
                telemetry.IsLocked, telemetry.IsEngineEnabled, telemetry.Timestamp);
            await db.SaveChangesAsync(ct);
        }

        return AdminCarDto.From(car);
    }
}

/// <summary>Who is using a car right now (shown in the operator's car panel).</summary>
public record ActiveRentalInfo(Guid Id, RentalStatus Status, string UserPhone, string? UserName);

internal static class FleetLoading
{
    public static async Task<Dictionary<Guid, ActiveRentalInfo>> ActiveRentalsByCarAsync(
        this IApplicationDbContext db, Guid? carId, CancellationToken ct)
    {
        var query = db.Rentals.AsNoTracking().Where(r => Rental.ActiveStatuses.Contains(r.Status));
        if (carId is { } id) query = query.Where(r => r.CarId == id);

        var rows = await query
            .Join(db.Users.AsNoTracking(), r => r.UserId, u => u.Id,
                (r, u) => new { r.CarId, r.Id, r.Status, u.PhoneNumber, u.FullName })
            .ToListAsync(ct);
        return rows.ToDictionary(x => x.CarId, x => new ActiveRentalInfo(x.Id, x.Status, x.PhoneNumber, x.FullName));
    }

    public static async Task<Car> LoadCarAsync(this IApplicationDbContext db, Guid id, CancellationToken ct) =>
        await db.Cars.FirstOrDefaultAsync(c => c.Id == id, ct) ?? throw new NotFoundException("Car not found.");
}
