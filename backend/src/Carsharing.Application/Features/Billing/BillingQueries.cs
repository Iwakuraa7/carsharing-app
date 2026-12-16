using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Fines;
using Carsharing.Application.Features.Rentals;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Carsharing.Application.Features.Billing;

public record UnpaidTripDto(Guid RentalId, DateTime EndedAt, string CarModel, string CarPlate, long TotalTyiyn, long DueTyiyn);

/// <summary>Everything the Payment screen shows: cards, debts (trips and fines) and the deposit amount.</summary>
/// <param name="AmountDueTyiyn">Everything owed: unpaid trips and unpaid fines.</param>
public record BillingDto(
    List<PaymentCardDto> Cards,
    List<UnpaidTripDto> UnpaidTrips,
    long AmountDueTyiyn,
    long DepositTyiyn,
    List<FineDto> UnpaidFines);

public record GetBillingQuery : IRequest<BillingDto>;

public class GetBillingHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    TimeProvider clock,
    IOptions<RentalSettings> settings) : IRequestHandler<GetBillingQuery, BillingDto>
{
    public async Task<BillingDto> Handle(GetBillingQuery request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var now = clock.GetUtcNow().UtcDateTime;

        var cards = await db.PaymentCards.AsNoTracking()
            .Where(c => c.UserId == userId && c.RemovedAt == null)
            .OrderByDescending(c => c.IsDefault).ThenByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        var unpaid = await db.Rentals.AsNoTracking()
            .Where(r => r.UserId == userId && r.PaymentStatus == PaymentStatus.Unpaid)
            .OrderBy(r => r.EndedAt)
            .Join(db.Cars.AsNoTracking(), r => r.CarId, c => c.Id, (r, c) => new { Rental = r, Car = c })
            .ToListAsync(ct);

        var trips = unpaid
            .Select(x => new UnpaidTripDto(x.Rental.Id, x.Rental.EndedAt ?? x.Rental.ReservedAt,
                $"{x.Car.Make} {x.Car.Model}", x.Car.PlateNumber, x.Rental.TotalPriceTyiyn, x.Rental.AmountDueTyiyn))
            .ToList();

        var fines = await FineDto.LoadAsync(db, db.Fines.Where(f => f.UserId == userId && f.Status == FineStatus.Unpaid), ct);

        return new BillingDto(
            cards.Select(c => PaymentCardDto.From(c, now)).ToList(),
            trips,
            trips.Sum(t => t.DueTyiyn) + fines.Sum(f => f.AmountTyiyn),
            settings.Value.DepositTyiyn,
            fines);
    }
}

// ---- Pay for an unpaid trip ----

/// <param name="CardId">The card to pay with; the default card when empty.</param>
public record PayRentalCommand(Guid RentalId, Guid? CardId) : IRequest<RentalDto>;

public class PayRentalHandler(IApplicationDbContext db, ICurrentUser currentUser, BillingService billing, TimeProvider clock)
    : IRequestHandler<PayRentalCommand, RentalDto>
{
    public async Task<RentalDto> Handle(PayRentalCommand request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var rental = await db.Rentals.FirstOrDefaultAsync(r => r.Id == request.RentalId && r.UserId == userId, ct)
                     ?? throw new NotFoundException("Rental not found.");
        if (rental.PaymentStatus != PaymentStatus.Unpaid) throw new ConflictException("Nothing is owed for this trip.");

        var card = request.CardId is { } cardId
            ? await db.PaymentCards.FirstOrDefaultAsync(c => c.Id == cardId && c.UserId == userId && c.RemovedAt == null, ct)
              ?? throw new NotFoundException("Card not found.")
            : await billing.DefaultCardAsync(userId, ct)
              ?? throw new PaymentRequiredException("Add a bank card to pay.", "no_card");

        await billing.PayDebtAsync(rental, card, null, ct);

        var car = await db.Cars.AsNoTracking().FirstAsync(c => c.Id == rental.CarId, ct);
        return RentalDto.From(rental, car, clock.GetUtcNow().UtcDateTime);
    }
}

// ---- Background: finish settlements interrupted by a crash or a bank timeout ----

public record SettlePendingPaymentsCommand : IRequest<int>;

public class SettlePendingPaymentsHandler(IApplicationDbContext db, BillingService billing, TimeProvider clock)
    : IRequestHandler<SettlePendingPaymentsCommand, int>
{
    /// <summary>Rentals that just ended are being settled by their own request; leave them that long.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

    public async Task<int> Handle(SettlePendingPaymentsCommand request, CancellationToken ct)
    {
        var before = clock.GetUtcNow().UtcDateTime - Grace;
        var pending = await db.Rentals
            .Where(r => r.PaymentStatus == PaymentStatus.Pending && r.EndedAt <= before)
            .OrderBy(r => r.EndedAt)
            .Take(50)
            .ToListAsync(ct);

        var settled = 0;
        foreach (var rental in pending)
        {
            try
            {
                await billing.SettleAsync(rental, ct);
                settled++;
            }
            catch (DbUpdateConcurrencyException)
            {
                db.ChangeTracker.Clear(); // settled by someone else meanwhile
                return settled;
            }
        }
        return settled;
    }
}
