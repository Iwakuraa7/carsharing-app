using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Fines;
using Carsharing.Application.Features.Admin.Rentals;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Application.Features.Notifications;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Customers;

// ---- List ----

public enum CustomerFilter
{
    All,
    /// <summary>Approved and allowed to drive.</summary>
    Verified,
    /// <summary>Waiting for an operator to check their documents.</summary>
    Pending,
    /// <summary>Owe money for a trip the bank refused.</summary>
    WithDebt,
    Blocked
}

public enum CustomerSort
{
    Newest,
    MostTrips,
    MostSpent,
    LastTrip
}

/// <param name="SpentTyiyn">Paid for trips, minus refunds.</param>
/// <param name="DebtTyiyn">Still owed for trips the bank refused.</param>
public record CustomerListItem(
    Guid Id,
    string PhoneNumber,
    string? FullName,
    VerificationStatus VerificationStatus,
    bool IsBlocked,
    DateTime CreatedAt,
    int Trips,
    long SpentTyiyn,
    long DebtTyiyn,
    DateTime? LastTripAt);

public record GetCustomersQuery(
    string? Search = null,
    CustomerFilter Filter = CustomerFilter.All,
    CustomerSort Sort = CustomerSort.Newest,
    int Page = 1,
    int PageSize = 25) : IRequest<PagedResult<CustomerListItem>>;

public class GetCustomersValidator : AbstractValidator<GetCustomersQuery>
{
    public GetCustomersValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search).MaximumLength(100);
    }
}

public class GetCustomersHandler(IApplicationDbContext db)
    : IRequestHandler<GetCustomersQuery, PagedResult<CustomerListItem>>
{
    public async Task<PagedResult<CustomerListItem>> Handle(GetCustomersQuery request, CancellationToken ct)
    {
        var users = db.Users.AsNoTracking().Where(u => u.Role == UserRole.Customer);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            var digits = new string(term.Where(char.IsDigit).ToArray());
            users = users.Where(u =>
                (digits.Length >= 3 && u.PhoneNumber.Contains(digits)) ||
                (u.FullName != null && u.FullName.ToLower().Contains(term)));
        }

        users = request.Filter switch
        {
            CustomerFilter.Verified => users.Where(u => u.VerificationStatus == VerificationStatus.Approved && u.BlockedAt == null),
            CustomerFilter.Pending => users.Where(u => u.VerificationStatus == VerificationStatus.Pending),
            CustomerFilter.Blocked => users.Where(u => u.BlockedAt != null),
            _ => users
        };

        // One row per customer with their totals; the database does the counting.
        var rows = users.Select(u => new
        {
            User = u,
            Trips = db.Rentals.Count(r => r.UserId == u.Id && r.Status == RentalStatus.Completed),
            Spent = db.Rentals.Where(r => r.UserId == u.Id).Sum(r => r.PaidTyiyn - r.RefundedTyiyn),
            Debt = db.Rentals.Where(r => r.UserId == u.Id && r.PaymentStatus == PaymentStatus.Unpaid)
                       .Sum(r => r.TotalPriceTyiyn - r.PaidTyiyn) +
                   db.Fines.Where(f => f.UserId == u.Id && f.Status == FineStatus.Unpaid).Sum(f => f.AmountTyiyn),
            LastTripAt = db.Rentals.Where(r => r.UserId == u.Id).Max(r => (DateTime?)r.ReservedAt)
        });

        if (request.Filter == CustomerFilter.WithDebt) rows = rows.Where(x => x.Debt > 0);

        rows = request.Sort switch
        {
            CustomerSort.MostTrips => rows.OrderByDescending(x => x.Trips).ThenByDescending(x => x.User.CreatedAt),
            CustomerSort.MostSpent => rows.OrderByDescending(x => x.Spent).ThenByDescending(x => x.User.CreatedAt),
            CustomerSort.LastTrip => rows.OrderByDescending(x => x.LastTripAt.HasValue)
                .ThenByDescending(x => x.LastTripAt).ThenByDescending(x => x.User.CreatedAt),
            _ => rows.OrderByDescending(x => x.User.CreatedAt)
        };

        var total = await rows.CountAsync(ct);
        var items = await rows
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(x => new CustomerListItem(
                x.User.Id, x.User.PhoneNumber, x.User.FullName, x.User.VerificationStatus, x.User.BlockedAt != null,
                x.User.CreatedAt, x.Trips, x.Spent, x.Debt, x.LastTripAt))
            .ToListAsync(ct);

        return new PagedResult<CustomerListItem>(items, request.Page, request.PageSize, total);
    }
}

// ---- One customer ----

public record CustomerStats(
    int Trips,
    int CancelledBookings,
    long SpentTyiyn,
    long RefundedTyiyn,
    long DebtTyiyn,
    int DrivingSeconds,
    int DistanceKm,
    DateTime? FirstTripAt,
    DateTime? LastTripAt,
    long FinesPaidTyiyn = 0);

public record CustomerCardDto(Guid Id, string Label, int ExpMonth, int ExpYear, bool IsDefault, DateTime CreatedAt, DateTime? RemovedAt);

public record CustomerDetailsDto(
    Guid Id,
    string PhoneNumber,
    string? FullName,
    VerificationStatus VerificationStatus,
    DateTime CreatedAt,
    bool IsBlocked,
    string? BlockReason,
    DateTime? BlockedAt,
    int Phones,
    CustomerStats Stats,
    IReadOnlyList<CustomerCardDto> Cards,
    IReadOnlyList<AdminRentalDto> Rentals,
    IReadOnlyList<AdminFineDto> Fines);

/// <summary>Everything about one customer's activity: trips, money, cards. Documents come from the users API.</summary>
public record GetCustomerQuery(Guid Id) : IRequest<CustomerDetailsDto>;

public class GetCustomerHandler(IApplicationDbContext db, TimeProvider clock) : IRequestHandler<GetCustomerQuery, CustomerDetailsDto>
{
    /// <summary>Recent rentals shown on the page; the Rentals page has the rest.</summary>
    public const int RecentRentals = 50;

    public Task<CustomerDetailsDto> Handle(GetCustomerQuery request, CancellationToken ct) =>
        LoadAsync(db, clock, request.Id, ct);

    internal static async Task<CustomerDetailsDto> LoadAsync(IApplicationDbContext db, TimeProvider clock, Guid id, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id, ct)
                   ?? throw new NotFoundException("Customer not found.");

        var rentals = await db.Rentals.AsNoTracking().Where(r => r.UserId == user.Id).ToListAsync(ct);
        var completed = rentals.Where(r => r.Status == RentalStatus.Completed).ToList();
        var fines = await AdminFineDto.LoadAsync(db, db.Fines.Where(f => f.UserId == user.Id), ct);
        var stats = new CustomerStats(
            completed.Count,
            rentals.Count(r => r.Status == RentalStatus.Cancelled),
            rentals.Sum(r => r.PaidTyiyn - r.RefundedTyiyn),
            rentals.Sum(r => r.RefundedTyiyn),
            rentals.Sum(r => r.AmountDueTyiyn) + fines.Where(f => f.Status == FineStatus.Unpaid).Sum(f => f.AmountTyiyn),
            completed.Sum(r => r.DrivingSeconds),
            completed.Sum(r => r.StartOdometerKm is { } s && r.EndOdometerKm is { } e ? Math.Max(0, e - s) : 0),
            completed.Count > 0 ? completed.Min(r => r.ReservedAt) : null,
            completed.Count > 0 ? completed.Max(r => r.ReservedAt) : null,
            fines.Where(f => f.Status == FineStatus.Paid).Sum(f => f.AmountTyiyn));

        var cards = await db.PaymentCards.AsNoTracking()
            .Where(c => c.UserId == user.Id)
            .OrderBy(c => c.RemovedAt != null).ThenByDescending(c => c.IsDefault).ThenByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        var recentIds = rentals.OrderByDescending(r => r.ReservedAt).Take(RecentRentals).ToDictionary(r => r.Id);
        var carIds = recentIds.Values.Select(r => r.CarId).Distinct().ToList();
        var cars = await db.Cars.AsNoTracking().Where(c => carIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var now = clock.GetUtcNow().UtcDateTime;
        var recent = recentIds.Values
            .OrderByDescending(r => r.ReservedAt)
            .Select(r => AdminRentalDto.From(r, cars[r.CarId], user, now))
            .ToList();

        var phones = await db.PushDevices.CountAsync(d => d.UserId == user.Id, ct);

        return new CustomerDetailsDto(
            user.Id, user.PhoneNumber, user.FullName, user.VerificationStatus, user.CreatedAt,
            user.IsBlocked, user.BlockReason, user.BlockedAt, phones, stats,
            cards.Select(c => new CustomerCardDto(c.Id, c.Label, c.ExpMonth, c.ExpYear, c.IsDefault, c.CreatedAt, c.RemovedAt)).ToList(),
            recent,
            fines);
    }
}

// ---- Block / unblock ----

/// <param name="Reason">Shown to the customer.</param>
public record BlockCustomerCommand(Guid Id, string Reason) : IRequest<CustomerDetailsDto>;

public class BlockCustomerValidator : AbstractValidator<BlockCustomerCommand>
{
    public BlockCustomerValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

/// <summary>
/// Stops a customer from booking. A rental already running is not touched: the operator can end it
/// separately if the car must come back now.
/// </summary>
public class BlockCustomerHandler(IApplicationDbContext db, TimeProvider clock, IPushNotifications push)
    : IRequestHandler<BlockCustomerCommand, CustomerDetailsDto>
{
    public async Task<CustomerDetailsDto> Handle(BlockCustomerCommand request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.Id, ct)
                   ?? throw new NotFoundException("Customer not found.");
        user.Block(request.Reason, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        push.Enqueue(user.Id, Notices.AccountBlocked(user.BlockReason!));
        return await GetCustomerHandler.LoadAsync(db, clock, user.Id, ct);
    }
}

public record UnblockCustomerCommand(Guid Id) : IRequest<CustomerDetailsDto>;

public class UnblockCustomerHandler(IApplicationDbContext db, TimeProvider clock, IPushNotifications push)
    : IRequestHandler<UnblockCustomerCommand, CustomerDetailsDto>
{
    public async Task<CustomerDetailsDto> Handle(UnblockCustomerCommand request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.Id == request.Id, ct)
                   ?? throw new NotFoundException("Customer not found.");
        if (!user.IsBlocked) throw new ConflictException("This account isn't blocked.");
        user.Unblock();
        await db.SaveChangesAsync(ct);
        push.Enqueue(user.Id, Notices.AccountUnblocked());
        return await GetCustomerHandler.LoadAsync(db, clock, user.Id, ct);
    }
}
