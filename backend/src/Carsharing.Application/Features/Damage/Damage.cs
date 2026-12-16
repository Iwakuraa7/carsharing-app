using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Profile.UploadDocument;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Damage;

/// <summary>A damage report as its reporter sees it.</summary>
public record DamageReportDto(
    Guid Id,
    DamageArea Area,
    string Description,
    DamageStatus Status,
    bool FoundAtInspection,
    DateTime CreatedAt,
    IReadOnlyList<Guid> PhotoIds,
    string? ReviewNote)
{
    public static DamageReportDto From(DamageReport d) => new(d.Id, d.Area, d.Description, d.Status,
        d.FoundAtInspection, d.CreatedAt, d.Photos.OrderBy(p => p.CreatedAt).Select(p => p.Id).ToList(), d.ReviewNote);
}

/// <summary>Damage already known on a car, shown during the inspection so it isn't reported twice.</summary>
public record KnownDamageDto(
    Guid Id,
    DamageArea Area,
    string Description,
    DamageStatus Status,
    DateTime CreatedAt,
    IReadOnlyList<Guid> PhotoIds,
    bool ReportedByYou);

public record UploadedPhoto(Stream Content, long Length, string ContentType);

// ---- Report ----

/// <summary>
/// Reports damage or dirt on the car of the customer's current rental, with 1-6 photos. During the inspection
/// it records that the damage was there before the trip; during a trip it reports an accident.
/// </summary>
public record ReportDamageCommand(Guid RentalId, DamageArea Area, string Description, IReadOnlyList<UploadedPhoto> Photos)
    : IRequest<DamageReportDto>;

public class ReportDamageValidator : AbstractValidator<ReportDamageCommand>
{
    public ReportDamageValidator()
    {
        RuleFor(x => x.Area).IsInEnum();
        RuleFor(x => x.Description).NotEmpty().WithMessage("Describe the damage.")
            .MaximumLength(DamageReport.MaxDescriptionLength);
        RuleFor(x => x.Photos.Count).InclusiveBetween(1, DamageReport.MaxPhotos)
            .WithMessage($"Add 1 to {DamageReport.MaxPhotos} photos.");
        RuleForEach(x => x.Photos).ChildRules(photo =>
        {
            photo.RuleFor(p => p.Length).GreaterThan(0).LessThanOrEqualTo(UploadDocumentCommandValidator.MaxBytes)
                .WithMessage("Each photo must be smaller than 10 MB.");
            photo.RuleFor(p => p.ContentType)
                .Must(t => UploadDocumentCommandValidator.AllowedContentTypes.Contains(t.ToLowerInvariant()))
                .WithMessage("Upload JPEG, PNG, WEBP or HEIC photos.");
        });
    }
}

public class ReportDamageHandler(IApplicationDbContext db, ICurrentUser currentUser, IFileStorage storage, TimeProvider clock)
    : IRequestHandler<ReportDamageCommand, DamageReportDto>
{
    private static readonly RentalStatus[] AtTheCar = [RentalStatus.Inspection, RentalStatus.Driving, RentalStatus.Parked];

    public async Task<DamageReportDto> Handle(ReportDamageCommand request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var rental = await db.Rentals.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.RentalId && r.UserId == userId, ct)
                     ?? throw new NotFoundException("Rental not found.");
        if (!AtTheCar.Contains(rental.Status))
            throw new ConflictException("You can report damage once the car is unlocked, until the end of the trip.");

        var now = clock.GetUtcNow().UtcDateTime;
        var report = DamageReport.Create(rental.CarId, rental.Id, userId, rental.Status == RentalStatus.Inspection,
            request.Area, request.Description, now);

        var uploaded = new List<string>();
        try
        {
            foreach (var photo in request.Photos)
            {
                var key = $"damage/{report.Id}/{Guid.NewGuid():N}";
                report.AddPhoto(key, photo.ContentType.ToLowerInvariant(), now);
                await storage.UploadAsync(key, photo.Content, photo.Length, photo.ContentType, ct);
                uploaded.Add(key);
            }

            db.DamageReports.Add(report);
            await db.SaveChangesAsync(ct);
        }
        catch
        {
            // Don't leave photos of a report that doesn't exist.
            foreach (var key in uploaded) await storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        return DamageReportDto.From(report);
    }
}

// ---- Known damage on the car ----

/// <summary>Open damage reports on the car of one of the customer's rentals.</summary>
public record GetCarDamageQuery(Guid RentalId) : IRequest<List<KnownDamageDto>>;

public class GetCarDamageHandler(IApplicationDbContext db, ICurrentUser currentUser)
    : IRequestHandler<GetCarDamageQuery, List<KnownDamageDto>>
{
    public async Task<List<KnownDamageDto>> Handle(GetCarDamageQuery request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var carId = await db.Rentals.Where(r => r.Id == request.RentalId && r.UserId == userId)
                        .Select(r => (Guid?)r.CarId).FirstOrDefaultAsync(ct)
                    ?? throw new NotFoundException("Rental not found.");

        var reports = await db.DamageReports.AsNoTracking().Include(d => d.Photos)
            .Where(d => d.CarId == carId && (d.Status == DamageStatus.New || d.Status == DamageStatus.Confirmed))
            .OrderByDescending(d => d.CreatedAt)
            .ToListAsync(ct);

        return reports.Select(d => new KnownDamageDto(d.Id, d.Area, d.Description, d.Status, d.CreatedAt,
            d.Photos.OrderBy(p => p.CreatedAt).Select(p => p.Id).ToList(), d.ReporterId == userId)).ToList();
    }
}

// ---- Photos ----

public record DamagePhotoFile(Stream Content, string ContentType);

/// <summary>
/// One photo of a damage report. Operators see all of them; a customer sees the photos of their own reports and
/// of open damage on the car they are renting now.
/// </summary>
public record GetDamagePhotoQuery(Guid ReportId, Guid PhotoId) : IRequest<DamagePhotoFile>;

public class GetDamagePhotoHandler(IApplicationDbContext db, ICurrentUser currentUser, IFileStorage storage)
    : IRequestHandler<GetDamagePhotoQuery, DamagePhotoFile>
{
    public async Task<DamagePhotoFile> Handle(GetDamagePhotoQuery request, CancellationToken ct)
    {
        var report = await db.DamageReports.AsNoTracking().Include(d => d.Photos)
                         .FirstOrDefaultAsync(d => d.Id == request.ReportId, ct)
                     ?? throw new NotFoundException("Photo not found.");
        var photo = report.Photos.FirstOrDefault(p => p.Id == request.PhotoId)
                    ?? throw new NotFoundException("Photo not found.");

        var userId = currentUser.Id;
        var allowed = report.ReporterId == userId
                      || await db.Users.AnyAsync(u => u.Id == userId && u.Role == UserRole.Admin, ct)
                      || (report.IsOpen && await db.Rentals.AnyAsync(r =>
                          r.UserId == userId && r.CarId == report.CarId && Rental.ActiveStatuses.Contains(r.Status), ct));
        if (!allowed) throw new NotFoundException("Photo not found."); // don't reveal that it exists

        return new DamagePhotoFile(await storage.OpenReadAsync(photo.ObjectKey, ct), photo.ContentType);
    }
}
