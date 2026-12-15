using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Domain.Rentals;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Rentals;

/// <summary>The customer's current rental, or null. The app polls this while a rental is running.</summary>
public record GetActiveRentalQuery : IRequest<RentalDto?>;

public class GetActiveRentalHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<GetActiveRentalQuery, RentalDto?>
{
    public async Task<RentalDto?> Handle(GetActiveRentalQuery request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var row = await db.Rentals.AsNoTracking()
            .Where(r => r.UserId == userId && Rental.ActiveStatuses.Contains(r.Status))
            .Join(db.Cars.AsNoTracking(), r => r.CarId, c => c.Id, (r, c) => new { Rental = r, Car = c })
            .FirstOrDefaultAsync(ct);

        return row is null ? null : RentalDto.From(row.Rental, row.Car, clock.GetUtcNow().UtcDateTime);
    }
}

/// <summary>One of the customer's own rentals (e.g. the summary after finishing).</summary>
public record GetRentalQuery(Guid Id) : IRequest<RentalDto>;

public class GetRentalHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<GetRentalQuery, RentalDto>
{
    public async Task<RentalDto> Handle(GetRentalQuery request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var row = await db.Rentals.AsNoTracking()
                      .Where(r => r.Id == request.Id && r.UserId == userId)
                      .Join(db.Cars.AsNoTracking(), r => r.CarId, c => c.Id, (r, c) => new { Rental = r, Car = c })
                      .FirstOrDefaultAsync(ct)
                  ?? throw new NotFoundException("Rental not found.");

        return RentalDto.From(row.Rental, row.Car, clock.GetUtcNow().UtcDateTime);
    }
}

/// <summary>The customer's past rentals, newest first.</summary>
public record GetMyRentalsQuery : IRequest<List<RentalDto>>;

public class GetMyRentalsHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<GetMyRentalsQuery, List<RentalDto>>
{
    public async Task<List<RentalDto>> Handle(GetMyRentalsQuery request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var now = clock.GetUtcNow().UtcDateTime;
        var rows = await db.Rentals.AsNoTracking()
            .Where(r => r.UserId == userId)
            .OrderByDescending(r => r.ReservedAt)
            .Take(50)
            .Join(db.Cars.AsNoTracking(), r => r.CarId, c => c.Id, (r, c) => new { Rental = r, Car = c })
            .ToListAsync(ct);

        return rows.Select(x => RentalDto.From(x.Rental, x.Car, now)).ToList();
    }
}
