using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Notifications;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Fines;

public record AdminFineDto(
    Guid Id,
    Guid UserId,
    string UserPhone,
    string? UserName,
    Guid? RentalId,
    string? CarPlate,
    string? CarModel,
    Guid? DamageReportId,
    FineType Type,
    long AmountTyiyn,
    string Description,
    FineStatus Status,
    DateTime IssuedAt,
    DateTime? PaidAt,
    DateTime? CancelledAt,
    string? CancelReason)
{
    internal static async Task<List<AdminFineDto>> LoadAsync(IApplicationDbContext db, IQueryable<Fine> fines, CancellationToken ct)
    {
        var rows = await fines.AsNoTracking()
            .Join(db.Users.AsNoTracking(), f => f.UserId, u => u.Id, (f, u) => new { Fine = f, User = u })
            .GroupJoin(db.Rentals.AsNoTracking(), x => x.Fine.RentalId, r => r.Id, (x, rentals) => new { x.Fine, x.User, Rentals = rentals })
            .SelectMany(x => x.Rentals.DefaultIfEmpty(), (x, r) => new { x.Fine, x.User, Rental = r })
            .GroupJoin(db.Cars.AsNoTracking(), x => x.Rental != null ? x.Rental.CarId : (Guid?)null, c => (Guid?)c.Id, (x, cars) => new { x.Fine, x.User, Cars = cars })
            .SelectMany(x => x.Cars.DefaultIfEmpty(), (x, c) => new { x.Fine, x.User, Car = c })
            .ToListAsync(ct);

        return rows
            .OrderByDescending(x => x.Fine.IssuedAt)
            .Select(x => new AdminFineDto(
                x.Fine.Id, x.User.Id, x.User.PhoneNumber, x.User.FullName, x.Fine.RentalId, x.Car?.PlateNumber,
                x.Car is null ? null : $"{x.Car.Make} {x.Car.Model}", x.Fine.DamageReportId, x.Fine.Type,
                x.Fine.AmountTyiyn, x.Fine.Description, x.Fine.Status, x.Fine.IssuedAt, x.Fine.PaidAt,
                x.Fine.CancelledAt, x.Fine.CancelReason))
            .ToList();
    }

    internal static async Task<AdminFineDto> LoadOneAsync(IApplicationDbContext db, Guid id, CancellationToken ct) =>
        (await LoadAsync(db, db.Fines.Where(f => f.Id == id), ct)).Single();
}

// ---- List ----

/// <param name="UserId">Only one customer's fines.</param>
public record GetFinesQuery(FineStatus? Status = null, Guid? UserId = null, int Page = 1, int PageSize = 25)
    : IRequest<PagedResult<AdminFineDto>>;

public class GetFinesValidator : AbstractValidator<GetFinesQuery>
{
    public GetFinesValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public class GetFinesHandler(IApplicationDbContext db) : IRequestHandler<GetFinesQuery, PagedResult<AdminFineDto>>
{
    public async Task<PagedResult<AdminFineDto>> Handle(GetFinesQuery request, CancellationToken ct)
    {
        var query = db.Fines.AsQueryable();
        if (request.Status is { } status) query = query.Where(f => f.Status == status);
        if (request.UserId is { } userId) query = query.Where(f => f.UserId == userId);

        var total = await query.CountAsync(ct);
        var page = query.OrderByDescending(f => f.IssuedAt).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize);
        return new PagedResult<AdminFineDto>(await AdminFineDto.LoadAsync(db, page, ct), request.Page, request.PageSize, total);
    }
}

// ---- Issue ----

/// <summary>
/// Fines a customer and charges their default card at once. If the card is missing or refused, the fine stays
/// unpaid: the customer is told, can pay it in the app, and can't book until they do.
/// </summary>
public record IssueFineCommand(
    Guid UserId,
    FineType Type,
    long AmountTyiyn,
    string Description,
    Guid? RentalId = null,
    Guid? DamageReportId = null) : IRequest<AdminFineDto>;

public class IssueFineValidator : AbstractValidator<IssueFineCommand>
{
    public IssueFineValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.AmountTyiyn).InclusiveBetween(100, Fine.MaxAmountTyiyn)
            .WithMessage("The fine must be between 1 and 100 000 som.");
        RuleFor(x => x.Description).NotEmpty().WithMessage("Explain what the fine is for.")
            .MaximumLength(Fine.MaxDescriptionLength);
    }
}

public class IssueFineHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    BillingService billing,
    TimeProvider clock,
    IPushNotifications push) : IRequestHandler<IssueFineCommand, AdminFineDto>
{
    public async Task<AdminFineDto> Handle(IssueFineCommand request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.UserId, ct)
                   ?? throw new NotFoundException("Customer not found.");
        if (user.Role != UserRole.Customer) throw new ConflictException("Only customers can be fined.");

        if (request.RentalId is { } rentalId &&
            !await db.Rentals.AnyAsync(r => r.Id == rentalId && r.UserId == user.Id, ct))
            throw new NotFoundException("This customer has no such rental.");
        if (request.DamageReportId is { } reportId && !await db.DamageReports.AnyAsync(d => d.Id == reportId, ct))
            throw new NotFoundException("Damage report not found.");

        var fine = Fine.Issue(user.Id, request.RentalId, request.DamageReportId, request.Type, request.AmountTyiyn,
            request.Description, currentUser.Id, clock.GetUtcNow().UtcDateTime);
        db.Fines.Add(fine);

        if (await billing.DefaultCardAsync(user.Id, ct) is { } card)
            await billing.ChargeFineAsync(fine, card, currentUser.Id, ct); // saves the fine too
        else
            await db.SaveChangesAsync(ct);

        push.Enqueue(user.Id, Notices.FineIssued(fine));
        return await AdminFineDto.LoadOneAsync(db, fine.Id, ct);
    }
}

// ---- Charge again ----

public record ChargeFineCommand(Guid Id) : IRequest<AdminFineDto>;

public class ChargeFineHandler(IApplicationDbContext db, ICurrentUser currentUser, BillingService billing)
    : IRequestHandler<ChargeFineCommand, AdminFineDto>
{
    public async Task<AdminFineDto> Handle(ChargeFineCommand request, CancellationToken ct)
    {
        var fine = await db.Fines.FirstOrDefaultAsync(f => f.Id == request.Id, ct)
                   ?? throw new NotFoundException("Fine not found.");
        if (fine.Status != FineStatus.Unpaid) throw new ConflictException("This fine is not waiting for payment.");

        var card = await billing.DefaultCardAsync(fine.UserId, ct)
                   ?? throw new ConflictException("The customer has no card.");
        var (paid, error) = await billing.ChargeFineAsync(fine, card, currentUser.Id, ct);
        if (!paid) throw new ConflictException($"The charge failed again: {card.Label}: {error}");

        return await AdminFineDto.LoadOneAsync(db, fine.Id, ct);
    }
}

// ---- Cancel ----

/// <summary>Withdraws a fine issued by mistake. A paid fine is refunded in full.</summary>
public record CancelFineCommand(Guid Id, string Reason) : IRequest<AdminFineDto>;

public class CancelFineValidator : AbstractValidator<CancelFineCommand>
{
    public CancelFineValidator() =>
        RuleFor(x => x.Reason).NotEmpty().WithMessage("Explain why the fine is cancelled.")
            .MaximumLength(Fine.MaxDescriptionLength);
}

public class CancelFineHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    BillingService billing,
    TimeProvider clock,
    IPushNotifications push) : IRequestHandler<CancelFineCommand, AdminFineDto>
{
    public async Task<AdminFineDto> Handle(CancelFineCommand request, CancellationToken ct)
    {
        var fine = await db.Fines.FirstOrDefaultAsync(f => f.Id == request.Id, ct)
                   ?? throw new NotFoundException("Fine not found.");
        if (fine.Status == FineStatus.Cancelled) throw new ConflictException("This fine is already cancelled.");

        var refunded = fine.Status == FineStatus.Paid;
        if (refunded) await billing.RefundFineAsync(fine, request.Reason.Trim(), currentUser.Id, ct);

        fine.Cancel(request.Reason, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);

        push.Enqueue(fine.UserId, Notices.FineCancelled(fine, refunded));
        return await AdminFineDto.LoadOneAsync(db, fine.Id, ct);
    }
}
