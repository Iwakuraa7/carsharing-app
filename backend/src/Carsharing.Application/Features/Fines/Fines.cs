using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Billing;
using Carsharing.Domain.Fines;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Fines;

/// <summary>A fine as the customer sees it, with the trip it is for.</summary>
public record FineDto(
    Guid Id,
    FineType Type,
    long AmountTyiyn,
    string Description,
    FineStatus Status,
    DateTime IssuedAt,
    DateTime? PaidAt,
    DateTime? CancelledAt,
    string? CancelReason,
    Guid? RentalId,
    string? CarPlate,
    string? CarModel,
    DateTime? TripStartedAt)
{
    /// <summary>Loads fines with their trips, newest first.</summary>
    internal static async Task<List<FineDto>> LoadAsync(IApplicationDbContext db, IQueryable<Fine> fines, CancellationToken ct)
    {
        var rows = await fines.AsNoTracking()
            .OrderByDescending(f => f.IssuedAt)
            .GroupJoin(db.Rentals.AsNoTracking(), f => f.RentalId, r => r.Id, (f, rentals) => new { Fine = f, Rentals = rentals })
            .SelectMany(x => x.Rentals.DefaultIfEmpty(), (x, r) => new { x.Fine, Rental = r })
            .GroupJoin(db.Cars.AsNoTracking(), x => x.Rental != null ? x.Rental.CarId : (Guid?)null, c => (Guid?)c.Id, (x, cars) => new { x.Fine, x.Rental, Cars = cars })
            .SelectMany(x => x.Cars.DefaultIfEmpty(), (x, c) => new { x.Fine, x.Rental, Car = c })
            .ToListAsync(ct);

        return rows
            .OrderByDescending(x => x.Fine.IssuedAt)
            .Select(x => new FineDto(
                x.Fine.Id, x.Fine.Type, x.Fine.AmountTyiyn, x.Fine.Description, x.Fine.Status, x.Fine.IssuedAt,
                x.Fine.PaidAt, x.Fine.CancelledAt, x.Fine.CancelReason, x.Fine.RentalId,
                x.Car?.PlateNumber, x.Car is null ? null : $"{x.Car.Make} {x.Car.Model}",
                x.Rental?.InspectionStartedAt ?? x.Rental?.ReservedAt))
            .ToList();
    }
}

// ---- The customer's fines ----

public record GetMyFinesQuery : IRequest<List<FineDto>>;

public class GetMyFinesHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<GetMyFinesQuery, List<FineDto>>
{
    public Task<List<FineDto>> Handle(GetMyFinesQuery request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        return FineDto.LoadAsync(db, db.Fines.Where(f => f.UserId == userId), ct);
    }
}

/// <summary>The customer pays a fine the bank refused earlier.</summary>
/// <param name="CardId">The card to pay with; the default card when empty.</param>
public record PayFineCommand(Guid FineId, Guid? CardId) : IRequest<FineDto>;

public class PayFineHandler(IApplicationDbContext db, ICurrentUser currentUser, BillingService billing)
    : IRequestHandler<PayFineCommand, FineDto>
{
    public async Task<FineDto> Handle(PayFineCommand request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var fine = await db.Fines.FirstOrDefaultAsync(f => f.Id == request.FineId && f.UserId == userId, ct)
                   ?? throw new NotFoundException("Fine not found.");
        if (fine.Status != FineStatus.Unpaid) throw new ConflictException("This fine is not waiting for payment.");

        var card = request.CardId is { } cardId
            ? await db.PaymentCards.FirstOrDefaultAsync(c => c.Id == cardId && c.UserId == userId && c.RemovedAt == null, ct)
              ?? throw new NotFoundException("Card not found.")
            : await billing.DefaultCardAsync(userId, ct)
              ?? throw new PaymentRequiredException("Add a bank card to pay.", "no_card");

        var (paid, error) = await billing.ChargeFineAsync(fine, card, null, ct);
        if (!paid) throw new PaymentRequiredException($"{card.Label}: {error}", "card_declined");

        return (await FineDto.LoadAsync(db, db.Fines.Where(f => f.Id == fine.Id), ct)).Single();
    }
}
