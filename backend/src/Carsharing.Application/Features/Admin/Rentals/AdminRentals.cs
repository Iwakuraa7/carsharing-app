using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Notifications;
using Carsharing.Application.Features.Rentals;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Rentals;

public record AdminRentalDto(
    Guid Id,
    RentalStatus Status,
    Guid UserId,
    string UserPhone,
    string? UserName,
    Guid CarId,
    string CarPlate,
    string CarModel,
    DateTime ReservedAt,
    DateTime? InspectionStartedAt,
    DateTime? EndedAt,
    int DurationSeconds,
    int? DistanceKm,
    long PriceTyiyn,
    CancellationReason? CancellationReason,
    RentalPaymentDto Payment)
{
    public static AdminRentalDto From(Rental r, Car car, User user, DateTime now)
    {
        var dto = RentalDto.From(r, car, now);
        return new AdminRentalDto(
            r.Id, r.Status, user.Id, user.PhoneNumber, user.FullName,
            car.Id, car.PlateNumber, $"{car.Make} {car.Model}",
            r.ReservedAt, r.InspectionStartedAt, r.EndedAt,
            dto.InspectionSeconds + dto.DrivingSeconds + dto.ParkingSeconds,
            dto.DistanceKm, dto.PriceTyiyn, r.CancellationReason, dto.Payment);
    }
}

public enum RentalFilter
{
    Active,
    Completed,
    Cancelled,
    /// <summary>Ended, but the bank refused the money.</summary>
    Unpaid,
    All
}

public record GetRentalsQuery(RentalFilter Filter = RentalFilter.Active, int Page = 1, int PageSize = 25)
    : IRequest<PagedResult<AdminRentalDto>>;

public class GetRentalsValidator : AbstractValidator<GetRentalsQuery>
{
    public GetRentalsValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public class GetRentalsHandler(IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<GetRentalsQuery, PagedResult<AdminRentalDto>>
{
    public async Task<PagedResult<AdminRentalDto>> Handle(GetRentalsQuery request, CancellationToken ct)
    {
        var query = db.Rentals.AsNoTracking();
        query = request.Filter switch
        {
            RentalFilter.Active => query.Where(r => Rental.ActiveStatuses.Contains(r.Status)),
            RentalFilter.Completed => query.Where(r => r.Status == RentalStatus.Completed),
            RentalFilter.Cancelled => query.Where(r => r.Status == RentalStatus.Cancelled),
            RentalFilter.Unpaid => query.Where(r => r.PaymentStatus == PaymentStatus.Unpaid),
            _ => query
        };

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(r => r.ReservedAt)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Join(db.Cars.AsNoTracking(), r => r.CarId, c => c.Id, (r, c) => new { Rental = r, Car = c })
            .Join(db.Users.AsNoTracking(), x => x.Rental.UserId, u => u.Id, (x, u) => new { x.Rental, x.Car, User = u })
            .ToListAsync(ct);

        var now = clock.GetUtcNow().UtcDateTime;
        var items = rows
            .OrderByDescending(x => x.Rental.ReservedAt)
            .Select(x => AdminRentalDto.From(x.Rental, x.Car, x.User, now))
            .ToList();

        return new PagedResult<AdminRentalDto>(items, request.Page, request.PageSize, total);
    }
}

/// <summary>
/// Operator ends a rental (customer unreachable, car left with the doors open, a stuck app, …).
/// No zone check: the operator takes responsibility. The car is locked and immobilised if it answers.
/// </summary>
public record EndRentalByOperatorCommand(Guid RentalId) : IRequest<AdminRentalDto>;

public class EndRentalByOperatorHandler(
    IApplicationDbContext db,
    ICarGateway gateway,
    RentalOperations ops,
    BillingService billing,
    IPushNotifications push) : IRequestHandler<EndRentalByOperatorCommand, AdminRentalDto>
{
    public async Task<AdminRentalDto> Handle(EndRentalByOperatorCommand request, CancellationToken ct)
    {
        var rental = await db.Rentals.FirstOrDefaultAsync(r => r.Id == request.RentalId, ct)
                     ?? throw new NotFoundException("Rental not found.");
        if (!rental.IsActive) throw new ConflictException("This rental has already ended.");
        var car = await ops.LoadCarAsync(rental.CarId, ct);

        if (rental.Status != RentalStatus.Reserved)
        {
            // Best effort: a car with an open door or no signal must not block the operator.
            await gateway.SendCommandAsync(car.TelematicsId, CarCommand.DisableEngine, ct);
            await gateway.SendCommandAsync(car.TelematicsId, CarCommand.Lock, ct);
            await ops.RefreshAsync(car, ct);
        }

        if (rental.Status is RentalStatus.Reserved or RentalStatus.Inspection)
            rental.Cancel(car, CancellationReason.ByOperator, ops.Now);
        else
            rental.Complete(car, ops.Now, RentalActor.Operator);

        await ops.SaveAsync("The rental changed while you were ending it. Refresh and try again.", ct);
        push.Enqueue(rental.UserId, Notices.EndedByOperator(rental, car));
        await billing.TrySettleAsync(rental, ct);

        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == rental.UserId, ct);
        return AdminRentalDto.From(rental, car, user, ops.Now);
    }
}

// ---- One rental, in full ----

public record RentalEventDto(RentalEventType Type, RentalActor Actor, DateTime At, double? Latitude, double? Longitude, int? OdometerKm);

/// <summary>A rental with everything an operator needs to answer "why was I charged this?".</summary>
public record AdminRentalDetailDto(
    AdminRentalDto Rental,
    CarClass CarClass,
    DateTime ReservationExpiresAt,
    int InspectionSeconds,
    int DrivingSeconds,
    int ParkingSeconds,
    int FreeInspectionMinutes,
    long DrivingRateTyiynPerMinute,
    long ParkingRateTyiynPerMinute,
    int? StartOdometerKm,
    int? EndOdometerKm,
    double? StartLatitude,
    double? StartLongitude,
    double? EndLatitude,
    double? EndLongitude,
    IReadOnlyList<RentalEventDto> Events,
    IReadOnlyList<Payments.AdminPaymentDto> Payments);

public record GetRentalDetailQuery(Guid Id) : IRequest<AdminRentalDetailDto>;

public class GetRentalDetailHandler(IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<GetRentalDetailQuery, AdminRentalDetailDto>
{
    public async Task<AdminRentalDetailDto> Handle(GetRentalDetailQuery request, CancellationToken ct)
    {
        var rental = await db.Rentals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.Id, ct)
                     ?? throw new NotFoundException("Rental not found.");
        var car = await db.Cars.AsNoTracking().FirstAsync(c => c.Id == rental.CarId, ct);
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == rental.UserId, ct);
        var now = clock.GetUtcNow().UtcDateTime;

        var events = await TimelineAsync(db, rental, ct);

        var payments = await new Payments.GetPaymentsHandler(db)
            .Handle(new Payments.GetPaymentsQuery(rental.Id, PageSize: 200), ct);

        return new AdminRentalDetailDto(
            AdminRentalDto.From(rental, car, user, now),
            car.Class,
            rental.ReservationExpiresAt,
            rental.InspectionSecondsAt(now),
            rental.DrivingSecondsAt(now),
            rental.ParkingSecondsAt(now),
            rental.FreeInspectionMinutes,
            rental.DrivingRateTyiynPerMinute,
            rental.ParkingRateTyiynPerMinute,
            rental.StartOdometerKm,
            rental.EndOdometerKm,
            rental.StartLocation?.Y,
            rental.StartLocation?.X,
            rental.EndLocation?.Y,
            rental.EndLocation?.X,
            events,
            payments.Items.OrderBy(p => p.CreatedAt).ToList());
    }

    /// <summary>The rental's steps in order. Rentals from before the event log get them from their timestamps.</summary>
    internal static async Task<List<RentalEventDto>> TimelineAsync(IApplicationDbContext db, Rental rental, CancellationToken ct)
    {
        var events = await db.RentalEvents.AsNoTracking()
            .Where(e => e.RentalId == rental.Id)
            .OrderBy(e => e.At).ThenBy(e => e.Type)
            .Select(e => new RentalEventDto(e.Type, e.Actor, e.At, e.Latitude, e.Longitude, e.OdometerKm))
            .ToListAsync(ct);
        return events.Count > 0 ? events : Reconstruct(rental);
    }

    /// <summary>The main steps, from the rental's own timestamps (parking pauses can't be recovered).</summary>
    private static List<RentalEventDto> Reconstruct(Rental r)
    {
        var list = new List<RentalEventDto> { new(RentalEventType.Reserved, RentalActor.Customer, r.ReservedAt, null, null, null) };
        if (r.InspectionStartedAt is { } inspection)
            list.Add(new(RentalEventType.InspectionStarted, RentalActor.Customer, inspection,
                r.StartLocation?.Y, r.StartLocation?.X, r.StartOdometerKm));
        if (r.DrivingStartedAt is { } driving)
            list.Add(new(RentalEventType.DrivingStarted, RentalActor.Customer, driving, null, null, null));
        if (r.EndedAt is { } ended)
            list.Add(new(r.Status == RentalStatus.Completed ? RentalEventType.Completed : RentalEventType.Cancelled,
                r.CancellationReason switch
                {
                    CancellationReason.ByOperator => RentalActor.Operator,
                    CancellationReason.ReservationExpired => RentalActor.System,
                    _ => RentalActor.Customer
                },
                ended, r.EndLocation?.Y, r.EndLocation?.X, r.EndOdometerKm));
        return list;
    }
}
