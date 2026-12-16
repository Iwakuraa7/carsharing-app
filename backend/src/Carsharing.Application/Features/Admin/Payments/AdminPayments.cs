using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Rentals;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Application.Features.Billing;
using Carsharing.Domain.Payments;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Payments;

public record AdminPaymentDto(
    Guid Id,
    DateTime CreatedAt,
    PaymentKind Kind,
    bool Succeeded,
    long AmountTyiyn,
    Guid UserId,
    string UserPhone,
    string? UserName,
    Guid? RentalId,
    string? CardLabel,
    string? Error,
    string? Note,
    Guid? FineId = null);

// ---- The ledger ----

/// <param name="RentalId">Only the payments of one rental.</param>
/// <param name="FailedOnly">Only refused calls, to spot card problems.</param>
/// <param name="FineId">Only the payments of one fine.</param>
public record GetPaymentsQuery(Guid? RentalId = null, bool FailedOnly = false, int Page = 1, int PageSize = 50, Guid? FineId = null)
    : IRequest<PagedResult<AdminPaymentDto>>;

public class GetPaymentsValidator : AbstractValidator<GetPaymentsQuery>
{
    public GetPaymentsValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 200);
    }
}

public class GetPaymentsHandler(IApplicationDbContext db) : IRequestHandler<GetPaymentsQuery, PagedResult<AdminPaymentDto>>
{
    public async Task<PagedResult<AdminPaymentDto>> Handle(GetPaymentsQuery request, CancellationToken ct)
    {
        var query = db.Payments.AsNoTracking();
        if (request.RentalId is { } rentalId) query = query.Where(p => p.RentalId == rentalId);
        if (request.FineId is { } fineId) query = query.Where(p => p.FineId == fineId);
        if (request.FailedOnly) query = query.Where(p => !p.Succeeded);

        var total = await query.CountAsync(ct);
        var rows = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Join(db.Users.AsNoTracking(), p => p.UserId, u => u.Id, (p, u) => new { Payment = p, User = u })
            .GroupJoin(db.PaymentCards.AsNoTracking(), x => x.Payment.CardId, c => c.Id,
                (x, cards) => new { x.Payment, x.User, Cards = cards })
            .SelectMany(x => x.Cards.DefaultIfEmpty(), (x, card) => new { x.Payment, x.User, Card = card })
            .ToListAsync(ct);

        var items = rows
            .OrderByDescending(x => x.Payment.CreatedAt)
            .Select(x => new AdminPaymentDto(
                x.Payment.Id, x.Payment.CreatedAt, x.Payment.Kind, x.Payment.Succeeded, x.Payment.AmountTyiyn,
                x.User.Id, x.User.PhoneNumber, x.User.FullName, x.Payment.RentalId,
                x.Card?.Label, x.Payment.Error, x.Payment.Note, x.Payment.FineId))
            .ToList();

        return new PagedResult<AdminPaymentDto>(items, request.Page, request.PageSize, total);
    }
}

// ---- Refund ----

/// <summary>Returns money for a paid rental (a complaint, a car that broke down, …). Partial refunds are fine.</summary>
public record RefundRentalCommand(Guid RentalId, long AmountTyiyn, string Reason) : IRequest<AdminRentalDto>;

public class RefundRentalValidator : AbstractValidator<RefundRentalCommand>
{
    public RefundRentalValidator()
    {
        RuleFor(x => x.AmountTyiyn).GreaterThan(0);
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Say why the money is returned.").MaximumLength(300);
    }
}

public class RefundRentalHandler(IApplicationDbContext db, ICurrentUser currentUser, BillingService billing, TimeProvider clock)
    : IRequestHandler<RefundRentalCommand, AdminRentalDto>
{
    public async Task<AdminRentalDto> Handle(RefundRentalCommand request, CancellationToken ct)
    {
        var rental = await db.Rentals.FirstOrDefaultAsync(r => r.Id == request.RentalId, ct)
                     ?? throw new NotFoundException("Rental not found.");
        await billing.RefundAsync(rental, request.AmountTyiyn, request.Reason.Trim(), currentUser.Id, ct);
        return await AdminRentalView.LoadAsync(db, rental, clock, ct);
    }
}

// ---- Retry an unpaid trip ----

/// <summary>Tries the customer's default card again for an unpaid trip (e.g. after they topped it up).</summary>
public record RetryRentalChargeCommand(Guid RentalId) : IRequest<AdminRentalDto>;

public class RetryRentalChargeHandler(IApplicationDbContext db, ICurrentUser currentUser, BillingService billing, TimeProvider clock)
    : IRequestHandler<RetryRentalChargeCommand, AdminRentalDto>
{
    public async Task<AdminRentalDto> Handle(RetryRentalChargeCommand request, CancellationToken ct)
    {
        var rental = await db.Rentals.FirstOrDefaultAsync(r => r.Id == request.RentalId, ct)
                     ?? throw new NotFoundException("Rental not found.");
        if (rental.PaymentStatus != PaymentStatus.Unpaid) throw new ConflictException("Nothing is owed for this rental.");

        var card = await billing.DefaultCardAsync(rental.UserId, ct)
                   ?? throw new ConflictException("The customer has no card. Ask them to add one in the app.");
        try
        {
            await billing.PayDebtAsync(rental, card, currentUser.Id, ct);
        }
        catch (PaymentRequiredException ex)
        {
            throw new ConflictException($"The charge failed again: {ex.Message}"); // not "payment required" for an operator
        }
        return await AdminRentalView.LoadAsync(db, rental, clock, ct);
    }
}

internal static class AdminRentalView
{
    public static async Task<AdminRentalDto> LoadAsync(IApplicationDbContext db, Domain.Rentals.Rental rental, TimeProvider clock, CancellationToken ct)
    {
        var car = await db.Cars.AsNoTracking().FirstAsync(c => c.Id == rental.CarId, ct);
        var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == rental.UserId, ct);
        return AdminRentalDto.From(rental, car, user, clock.GetUtcNow().UtcDateTime);
    }
}
