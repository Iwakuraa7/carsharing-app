using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Rentals;
using Carsharing.Application.Features.Damage;
using Carsharing.Application.Features.Fines;
using Carsharing.Domain.Payments;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Rentals;

/// <summary>One line of money on a receipt: the deposit, the charges, refunds.</summary>
/// <param name="Note">The reason given for a refund.</param>
public record ReceiptPaymentDto(PaymentKind Kind, bool Succeeded, long AmountTyiyn, string? CardLabel, DateTime CreatedAt, string? Note);

/// <summary>Everything about one of the customer's trips: what it cost and why, its steps, damage and fines.</summary>
public record TripReceiptDto(
    RentalDto Rental,
    IReadOnlyList<RentalEventDto> Events,
    IReadOnlyList<ReceiptPaymentDto> Payments,
    IReadOnlyList<DamageReportDto> Damage,
    IReadOnlyList<FineDto> Fines);

public record GetTripReceiptQuery(Guid RentalId) : IRequest<TripReceiptDto>;

public class GetTripReceiptHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<GetTripReceiptQuery, TripReceiptDto>
{
    public async Task<TripReceiptDto> Handle(GetTripReceiptQuery request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var rental = await db.Rentals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.RentalId && r.UserId == userId, ct)
                     ?? throw new NotFoundException("Rental not found.");
        var car = await db.Cars.AsNoTracking().FirstAsync(c => c.Id == rental.CarId, ct);

        var payments = await db.Payments.AsNoTracking()
            .Where(p => p.RentalId == rental.Id)
            .OrderBy(p => p.CreatedAt)
            .GroupJoin(db.PaymentCards.AsNoTracking(), p => p.CardId, c => (Guid?)c.Id, (p, cards) => new { Payment = p, Cards = cards })
            .SelectMany(x => x.Cards.DefaultIfEmpty(), (x, c) => new { x.Payment, Card = c })
            .ToListAsync(ct);

        var damage = await db.DamageReports.AsNoTracking().Include(d => d.Photos)
            .Where(d => d.RentalId == rental.Id && d.ReporterId == userId)
            .OrderBy(d => d.CreatedAt)
            .ToListAsync(ct);

        return new TripReceiptDto(
            RentalDto.From(rental, car, clock.GetUtcNow().UtcDateTime),
            await GetRentalDetailHandler.TimelineAsync(db, rental, ct),
            payments
                .OrderBy(x => x.Payment.CreatedAt)
                .Select(x => new ReceiptPaymentDto(x.Payment.Kind, x.Payment.Succeeded, x.Payment.AmountTyiyn, x.Card?.Label,
                    x.Payment.CreatedAt, x.Payment.Kind == PaymentKind.Refund ? x.Payment.Note : null))
                .ToList(),
            damage.Select(DamageReportDto.From).ToList(),
            await FineDto.LoadAsync(db, db.Fines.Where(f => f.RentalId == rental.Id && f.UserId == userId), ct));
    }
}
