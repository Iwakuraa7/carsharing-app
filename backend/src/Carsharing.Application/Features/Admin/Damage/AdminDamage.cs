using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Fines;
using Carsharing.Application.Features.Admin.Rentals;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Rentals;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Damage;

public record AdminDamageListItem(
    Guid Id,
    Guid CarId,
    string CarPlate,
    string CarModel,
    DamageArea Area,
    string Description,
    DamageStatus Status,
    bool FoundAtInspection,
    Guid ReporterId,
    string ReporterPhone,
    string? ReporterName,
    Guid? RentalId,
    DateTime CreatedAt,
    int PhotoCount)
{
    internal static async Task<List<AdminDamageListItem>> LoadAsync(IApplicationDbContext db, IQueryable<DamageReport> reports,
        CancellationToken ct)
    {
        var rows = await reports.AsNoTracking()
            .Join(db.Cars.AsNoTracking(), d => d.CarId, c => c.Id, (d, c) => new { Report = d, Car = c })
            .Join(db.Users.AsNoTracking(), x => x.Report.ReporterId, u => u.Id, (x, u) => new
            {
                x.Report, x.Car, User = u, Photos = db.DamagePhotos.Count(p => p.ReportId == x.Report.Id)
            })
            .ToListAsync(ct);

        return rows
            .OrderByDescending(x => x.Report.CreatedAt)
            .Select(x => new AdminDamageListItem(
                x.Report.Id, x.Car.Id, x.Car.PlateNumber, $"{x.Car.Make} {x.Car.Model}", x.Report.Area,
                x.Report.Description, x.Report.Status, x.Report.FoundAtInspection, x.User.Id, x.User.PhoneNumber,
                x.User.FullName, x.Report.RentalId, x.Report.CreatedAt, x.Photos))
            .ToList();
    }
}

/// <param name="LikelyResponsible">
/// Who probably caused it: for damage found at an inspection, the previous trip in this car; for damage
/// reported during a trip, that trip itself.
/// </param>
public record AdminDamageDetailDto(
    AdminDamageListItem Report,
    IReadOnlyList<Guid> PhotoIds,
    string? ReviewNote,
    DateTime? ReviewedAt,
    AdminRentalDto? LikelyResponsible,
    IReadOnlyList<AdminDamageListItem> OtherOpenDamage,
    IReadOnlyList<AdminFineDto> Fines);

// ---- List ----

/// <param name="Status">Only reports with this status; all when empty.</param>
public record GetDamageReportsQuery(DamageStatus? Status = null, Guid? CarId = null, int Page = 1, int PageSize = 25)
    : IRequest<PagedResult<AdminDamageListItem>>;

public class GetDamageReportsValidator : AbstractValidator<GetDamageReportsQuery>
{
    public GetDamageReportsValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public class GetDamageReportsHandler(IApplicationDbContext db)
    : IRequestHandler<GetDamageReportsQuery, PagedResult<AdminDamageListItem>>
{
    public async Task<PagedResult<AdminDamageListItem>> Handle(GetDamageReportsQuery request, CancellationToken ct)
    {
        var query = db.DamageReports.AsQueryable();
        if (request.Status is { } status) query = query.Where(d => d.Status == status);
        if (request.CarId is { } carId) query = query.Where(d => d.CarId == carId);

        var total = await query.CountAsync(ct);
        var page = query.OrderByDescending(d => d.CreatedAt).Skip((request.Page - 1) * request.PageSize).Take(request.PageSize);
        return new PagedResult<AdminDamageListItem>(await AdminDamageListItem.LoadAsync(db, page, ct), request.Page,
            request.PageSize, total);
    }
}

// ---- One report ----

public record GetDamageReportQuery(Guid Id) : IRequest<AdminDamageDetailDto>;

public class GetDamageReportHandler(IApplicationDbContext db, TimeProvider clock) : IRequestHandler<GetDamageReportQuery, AdminDamageDetailDto>
{
    public Task<AdminDamageDetailDto> Handle(GetDamageReportQuery request, CancellationToken ct) =>
        LoadAsync(db, clock, request.Id, ct);

    internal static async Task<AdminDamageDetailDto> LoadAsync(IApplicationDbContext db, TimeProvider clock, Guid id,
        CancellationToken ct)
    {
        var report = await db.DamageReports.AsNoTracking().Include(d => d.Photos).FirstOrDefaultAsync(d => d.Id == id, ct)
                     ?? throw new NotFoundException("Damage report not found.");
        var item = (await AdminDamageListItem.LoadAsync(db, db.DamageReports.Where(d => d.Id == id), ct)).Single();

        // Found before driving: whoever had the car last. Reported during a trip: that trip.
        var responsible = report.FoundAtInspection
            ? await db.Rentals.AsNoTracking()
                .Where(r => r.CarId == report.CarId && r.Status == RentalStatus.Completed && r.EndedAt <= report.CreatedAt &&
                            r.Id != report.RentalId)
                .OrderByDescending(r => r.EndedAt)
                .FirstOrDefaultAsync(ct)
            : await db.Rentals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == report.RentalId, ct);

        AdminRentalDto? responsibleDto = null;
        if (responsible is not null)
        {
            var car = await db.Cars.AsNoTracking().FirstAsync(c => c.Id == responsible.CarId, ct);
            var user = await db.Users.AsNoTracking().FirstAsync(u => u.Id == responsible.UserId, ct);
            responsibleDto = AdminRentalDto.From(responsible, car, user, clock.GetUtcNow().UtcDateTime);
        }

        var others = await AdminDamageListItem.LoadAsync(db, db.DamageReports.Where(d =>
            d.CarId == report.CarId && d.Id != report.Id &&
            (d.Status == DamageStatus.New || d.Status == DamageStatus.Confirmed)), ct);
        var fines = await AdminFineDto.LoadAsync(db, db.Fines.Where(f => f.DamageReportId == report.Id), ct);

        return new AdminDamageDetailDto(item, report.Photos.OrderBy(p => p.CreatedAt).Select(p => p.Id).ToList(),
            report.ReviewNote, report.ReviewedAt, responsibleDto, others, fines);
    }
}

// ---- Decision ----

/// <summary>Confirms, dismisses or closes (repaired) a damage report.</summary>
public record ReviewDamageCommand(Guid Id, DamageStatus Status, string? Note) : IRequest<AdminDamageDetailDto>;

public class ReviewDamageValidator : AbstractValidator<ReviewDamageCommand>
{
    public ReviewDamageValidator()
    {
        RuleFor(x => x.Status).IsInEnum().NotEqual(DamageStatus.New).WithMessage("Choose a decision.");
        RuleFor(x => x.Note).MaximumLength(500);
    }
}

public class ReviewDamageHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<ReviewDamageCommand, AdminDamageDetailDto>
{
    public async Task<AdminDamageDetailDto> Handle(ReviewDamageCommand request, CancellationToken ct)
    {
        var report = await db.DamageReports.FirstOrDefaultAsync(d => d.Id == request.Id, ct)
                     ?? throw new NotFoundException("Damage report not found.");
        report.Review(request.Status, request.Note, currentUser.Id, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return await GetDamageReportHandler.LoadAsync(db, clock, report.Id, ct);
    }
}
