using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Notifications;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Carsharing.Application.Features.Rentals;

// ---- Reserve ----

public record ReserveCarCommand(Guid CarId) : IRequest<RentalDto>;

public class ReserveCarHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    RentalOperations ops,
    BillingService billing,
    IOptions<RentalSettings> settings) : IRequestHandler<ReserveCarCommand, RentalDto>
{
    public async Task<RentalDto> Handle(ReserveCarCommand request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw new UnauthorizedException("Sign in again.");
        if (user.VerificationStatus != VerificationStatus.Approved)
            throw new ForbiddenException("Your documents haven't been approved yet.");
        if (user.IsBlocked)
            throw new ForbiddenException($"Your account is blocked: {user.BlockReason} Contact support to sort it out.");

        if (await db.Rentals.AnyAsync(r => r.UserId == userId && Rental.ActiveStatuses.Contains(r.Status), ct))
            throw new ConflictException("You already have an active rental.");
        await billing.EnsureNoDebtAsync(userId, ct);

        var car = await ops.LoadCarAsync(request.CarId, ct);
        if (car.Status != CarStatus.Available)
            throw new ConflictException("This car is no longer available.");

        // Block the deposit before touching the car, so a declined card changes nothing.
        var rentalId = Guid.NewGuid();
        var (card, hold, deposit) = await billing.PlaceDepositAsync(userId, rentalId, ct);

        var now = ops.Now;
        var rental = Rental.Reserve(userId, car, settings.Value.TariffFor(car.Class), now, rentalId);
        rental.AttachDeposit(card.Id, card.Label, hold, deposit);
        db.Rentals.Add(rental);

        // Two people may tap "Book" on the same car at once: the car's row version lets only one win.
        try
        {
            await ops.SaveAsync("Someone else has just booked this car.", ct);
        }
        catch (ConflictException)
        {
            await billing.ReleaseUnusedDepositAsync(userId, card.Id, hold, deposit);
            throw;
        }
        return RentalDto.From(rental, car, now);
    }
}

// ---- Inspection: unlock the car ----

/// <param name="Latitude">The customer's position, used to check they are standing next to the car.</param>
public record StartInspectionCommand(Guid RentalId, double? Latitude, double? Longitude) : IRequest<RentalDto>;

public class StartInspectionValidator : AbstractValidator<StartInspectionCommand>
{
    public StartInspectionValidator()
    {
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90).When(x => x.Latitude is not null);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180).When(x => x.Longitude is not null);
    }
}

public class StartInspectionHandler(
    ICurrentUser currentUser,
    RentalOperations ops,
    IOptions<RentalSettings> settings) : IRequestHandler<StartInspectionCommand, RentalDto>
{
    public async Task<RentalDto> Handle(StartInspectionCommand request, CancellationToken ct)
    {
        var (rental, car) = await ops.LoadOwnActiveAsync(request.RentalId, currentUser.Id, ct);
        if (rental.IsReservationExpired(ops.Now))
            throw new ConflictException("The reservation has expired. Book the car again.");
        if (rental.Status != RentalStatus.Reserved)
            throw new ConflictException("The car is already unlocked.");

        await ops.RefreshAsync(car, ct);

        var maxDistance = settings.Value.MaxUnlockDistanceMeters;
        if (maxDistance > 0)
        {
            if (request.Latitude is not { } lat || request.Longitude is not { } lng)
                throw new ConflictException("Turn on location so we can check you're next to the car.");

            var distance = Geo.DistanceMeters(lat, lng, car.Latitude, car.Longitude);
            if (distance > maxDistance)
                throw new ConflictException($"You're {Geo.Format(distance)} from the car. Come closer to unlock it.");
        }

        await ops.SendAsync(car, CarCommand.Unlock);
        rental.StartInspection(car, ops.Now);
        await ops.RefreshAsync(car, ct); // store "unlocked" now rather than at the next sync
        await ops.SaveAsync("The rental was changed by someone else. Refresh and try again.", ct);
        return RentalDto.From(rental, car, ops.Now);
    }
}

// ---- Drive: start the trip, or continue after parking ----

public record DriveCommand(Guid RentalId) : IRequest<RentalDto>;

public class DriveHandler(ICurrentUser currentUser, RentalOperations ops) : IRequestHandler<DriveCommand, RentalDto>
{
    public async Task<RentalDto> Handle(DriveCommand request, CancellationToken ct)
    {
        var (rental, car) = await ops.LoadOwnActiveAsync(request.RentalId, currentUser.Id, ct);
        if (rental.Status is not (RentalStatus.Inspection or RentalStatus.Parked))
            throw new ConflictException(rental.Status == RentalStatus.Driving
                ? "The trip is already running."
                : "Unlock and inspect the car first.");

        if (rental.Status == RentalStatus.Parked)
            await ops.SendAsync(car, CarCommand.Unlock, CarCommand.EnableEngine);
        else
            await ops.SendAsync(car, CarCommand.EnableEngine);

        rental.Drive(ops.Now);
        await ops.RefreshAsync(car, ct);
        await ops.SaveAsync("The rental was changed by someone else. Refresh and try again.", ct);
        return RentalDto.From(rental, car, ops.Now);
    }
}

// ---- Park: pause the trip ----

public record ParkCommand(Guid RentalId) : IRequest<RentalDto>;

public class ParkHandler(ICurrentUser currentUser, RentalOperations ops) : IRequestHandler<ParkCommand, RentalDto>
{
    public async Task<RentalDto> Handle(ParkCommand request, CancellationToken ct)
    {
        var (rental, car) = await ops.LoadOwnActiveAsync(request.RentalId, currentUser.Id, ct);
        if (rental.Status != RentalStatus.Driving)
            throw new ConflictException("Only a car that is being driven can be parked.");

        await ops.SendAsync(car, CarCommand.Lock, CarCommand.DisableEngine);
        rental.Park(ops.Now);
        await ops.RefreshAsync(car, ct);
        await ops.SaveAsync("The rental was changed by someone else. Refresh and try again.", ct);
        return RentalDto.From(rental, car, ops.Now);
    }
}

// ---- Finish ----

public record FinishRentalCommand(Guid RentalId) : IRequest<RentalDto>;

public class FinishRentalHandler(ICurrentUser currentUser, RentalOperations ops, BillingService billing)
    : IRequestHandler<FinishRentalCommand, RentalDto>
{
    public async Task<RentalDto> Handle(FinishRentalCommand request, CancellationToken ct)
    {
        var (rental, car) = await ops.LoadOwnActiveAsync(request.RentalId, currentUser.Id, ct);
        if (rental.Status is not (RentalStatus.Driving or RentalStatus.Parked))
            throw new ConflictException("The trip hasn't started yet. Cancel the reservation instead.");

        // Decide on where the car really is now, not on the last sync.
        if (await ops.RefreshAsync(car, ct) is null)
            throw new ConflictException("The car didn't respond. Move to a spot with better signal and try again.");
        await ops.EnsureParkingAllowedAsync(car.Location, ct);

        await ops.SendAsync(car, CarCommand.Lock, CarCommand.DisableEngine);
        rental.Complete(car, ops.Now);
        await ops.RefreshAsync(car, ct);
        await ops.SaveAsync("The rental was changed by someone else. Refresh and try again.", ct);
        await billing.TrySettleAsync(rental, ct);
        return RentalDto.From(rental, car, ops.Now);
    }
}

// ---- Cancel (before driving) ----

public record CancelRentalCommand(Guid RentalId) : IRequest<RentalDto>;

public class CancelRentalHandler(ICurrentUser currentUser, RentalOperations ops, BillingService billing)
    : IRequestHandler<CancelRentalCommand, RentalDto>
{
    public async Task<RentalDto> Handle(CancelRentalCommand request, CancellationToken ct)
    {
        var (rental, car) = await ops.LoadOwnActiveAsync(request.RentalId, currentUser.Id, ct);
        if (rental.Status is not (RentalStatus.Reserved or RentalStatus.Inspection))
            throw new ConflictException("The trip has started; finish it instead.");

        // During the inspection the doors are open: lock the car before handing it back.
        if (rental.Status == RentalStatus.Inspection)
            await ops.SendAsync(car, CarCommand.Lock, CarCommand.DisableEngine);

        rental.Cancel(car, CancellationReason.ByCustomer, ops.Now);
        await ops.RefreshAsync(car, ct);
        await ops.SaveAsync("The rental was changed by someone else. Refresh and try again.", ct);
        await billing.TrySettleAsync(rental, ct); // releases the deposit, or takes an overlong inspection
        return RentalDto.From(rental, car, ops.Now);
    }
}

// ---- Background: free cars whose reservation ran out ----

public record ExpireReservationsCommand : IRequest<int>;

public class ExpireReservationsHandler(
    IApplicationDbContext db,
    RentalOperations ops,
    BillingService billing,
    IPushNotifications push) : IRequestHandler<ExpireReservationsCommand, int>
{
    public async Task<int> Handle(ExpireReservationsCommand request, CancellationToken ct)
    {
        var now = ops.Now;
        var expired = await db.Rentals
            .Where(r => r.Status == RentalStatus.Reserved && r.ReservationExpiresAt <= now)
            .ToListAsync(ct);
        if (expired.Count == 0) return 0;

        var carIds = expired.Select(r => r.CarId).ToList();
        var cars = await db.Cars.Where(c => carIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);

        foreach (var rental in expired)
            rental.Cancel(cars[rental.CarId], CancellationReason.ReservationExpired, now);

        // If a customer unlocked the car at the same moment, their action wins; we'll retry next round.
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return 0;
        }

        foreach (var rental in expired)
            push.Enqueue(rental.UserId, Notices.ReservationExpired(rental, cars[rental.CarId]));

        // Release the deposits. After a failure the rest wait for SettlePendingPaymentsCommand.
        foreach (var rental in expired)
            if (!await billing.TrySettleAsync(rental, ct)) break;
        return expired.Count;
    }
}

// ---- Background: warn customers whose free reservation is about to run out ----

public record RemindExpiringReservationsCommand : IRequest<int>;

public class RemindExpiringReservationsHandler(
    IApplicationDbContext db,
    RentalOperations ops,
    IPushNotifications push,
    IOptions<RentalSettings> settings) : IRequestHandler<RemindExpiringReservationsCommand, int>
{
    public async Task<int> Handle(RemindExpiringReservationsCommand request, CancellationToken ct)
    {
        var minutes = settings.Value.ReminderMinutesBefore;
        if (minutes <= 0) return 0;

        var now = ops.Now;
        var before = TimeSpan.FromMinutes(minutes);
        var limit = now.Add(before);
        var due = (await db.Rentals
                .Where(r => r.Status == RentalStatus.Reserved && r.ReminderSentAt == null &&
                            r.ReservationExpiresAt > now && r.ReservationExpiresAt <= limit)
                .ToListAsync(ct))
            .Where(r => r.NeedsExpiryReminder(now, before))
            .ToList();
        if (due.Count == 0) return 0;

        var carIds = due.Select(r => r.CarId).ToList();
        var cars = await db.Cars.AsNoTracking().Where(c => carIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        foreach (var rental in due) rental.ReminderSentAt = now;

        // Saved first, so a reminder is never sent twice. If the customer unlocked the car meanwhile, skip this round.
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return 0;
        }

        foreach (var rental in due)
            push.Enqueue(rental.UserId, Notices.ReservationEndingSoon(rental, cars[rental.CarId], now));
        return due.Count;
    }
}
