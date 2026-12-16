using System.Globalization;
using System.Text;
using Carsharing.Application.Abstractions;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Reports;

/// <summary>Bishkek local time. Kyrgyzstan is UTC+6 all year (no daylight saving since 2005).</summary>
public static class BishkekTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(6);

    public static DateTime ToLocal(DateTime utc) => utc + Offset;

    /// <summary>The UTC instant when <paramref name="day"/> starts in Bishkek.</summary>
    public static DateTime StartOfDayUtc(DateOnly day) =>
        DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - Offset, DateTimeKind.Utc);

    public static DateOnly Today(TimeProvider clock) => DateOnly.FromDateTime(ToLocal(clock.GetUtcNow().UtcDateTime));
}

/// <summary>
/// Totals for a period. A rental counts in the period it <b>ended</b> in, with the money it brought in
/// (paid minus refunded), so a day's numbers don't change later except through refunds.
/// </summary>
/// <param name="UtilizationPercent">Share of the fleet's time spent with a customer (from unlocking to the end).</param>
/// <param name="FinesTyiyn">Fines collected in the period (charged minus refunded), counted when the money moved.
/// Not part of <paramref name="RevenueTyiyn"/>, which is trips only.</param>
public record ReportTotals(
    int Trips,
    int Cancelled,
    long RevenueTyiyn,
    long RefundsTyiyn,
    int AvgTripSeconds,
    long AvgTripPriceTyiyn,
    int DistanceKm,
    int NewCustomers,
    int ActiveCustomers,
    double UtilizationPercent,
    long FinesTyiyn);

public record ReportDay(DateOnly Date, int Trips, int Cancelled, long RevenueTyiyn, int NewCustomers);

public record ReportClass(CarClass Class, int Cars, int Trips, long RevenueTyiyn, long AvgTripPriceTyiyn);

public record ReportCar(Guid CarId, string PlateNumber, string Model, CarClass Class, int Trips, int RentedSeconds,
    long RevenueTyiyn, double UtilizationPercent);

/// <param name="Previous">The same totals for the period of the same length just before, to compare with.</param>
/// <param name="TripStartsByHour">Trips started in each Bishkek hour, 0-23.</param>
/// <param name="OutstandingDebtTyiyn">Owed right now for all refused trips, whatever the period.</param>
public record ReportDto(
    DateOnly From,
    DateOnly To,
    ReportTotals Totals,
    ReportTotals Previous,
    long OutstandingDebtTyiyn,
    IReadOnlyList<ReportDay> Days,
    IReadOnlyList<int> TripStartsByHour,
    IReadOnlyList<ReportClass> Classes,
    IReadOnlyList<ReportCar> Cars);

/// <param name="From">First day, Bishkek time.</param>
/// <param name="To">Last day, inclusive.</param>
public record GetReportQuery(DateOnly From, DateOnly To) : IRequest<ReportDto>;

public class ReportPeriodValidator : AbstractValidator<GetReportQuery>
{
    public const int MaxDays = 366;

    public ReportPeriodValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage("The end date is before the start date.");
        RuleFor(x => x).Must(x => x.To.DayNumber - x.From.DayNumber < MaxDays)
            .WithMessage($"Choose at most {MaxDays} days.");
    }
}

/// <summary>The columns of a rental the reports need, loaded once per period.</summary>
internal record ReportRental(
    Guid Id,
    Guid UserId,
    Guid CarId,
    RentalStatus Status,
    CancellationReason? CancellationReason,
    PaymentStatus PaymentStatus,
    DateTime ReservedAt,
    DateTime? InspectionStartedAt,
    DateTime? DrivingStartedAt,
    DateTime EndedAt,
    int DrivingSeconds,
    int ParkingSeconds,
    int? StartOdometerKm,
    int? EndOdometerKm,
    long TotalPriceTyiyn,
    long PaidTyiyn,
    long RefundedTyiyn)
{
    public long Revenue => PaidTyiyn - RefundedTyiyn;
    public int TripSeconds => DrivingSeconds + ParkingSeconds;
    public int DistanceKm => StartOdometerKm is { } s && EndOdometerKm is { } e ? Math.Max(0, e - s) : 0;

    /// <summary>Time the car was with the customer: from unlocking to the end.</summary>
    public int RentedSeconds => InspectionStartedAt is { } start ? Math.Max(0, (int)(EndedAt - start).TotalSeconds) : 0;

    public static async Task<List<ReportRental>> LoadEndedAsync(IApplicationDbContext db, DateTime fromUtc, DateTime toUtc,
        CancellationToken ct) =>
        await db.Rentals.AsNoTracking()
            .Where(r => r.EndedAt != null && r.EndedAt >= fromUtc && r.EndedAt < toUtc)
            .Select(r => new ReportRental(r.Id, r.UserId, r.CarId, r.Status, r.CancellationReason, r.PaymentStatus,
                r.ReservedAt, r.InspectionStartedAt, r.DrivingStartedAt, r.EndedAt!.Value, r.DrivingSeconds,
                r.ParkingSeconds, r.StartOdometerKm, r.EndOdometerKm, r.TotalPriceTyiyn, r.PaidTyiyn, r.RefundedTyiyn))
            .ToListAsync(ct);
}

public class GetReportHandler(IApplicationDbContext db) : IRequestHandler<GetReportQuery, ReportDto>
{
    public async Task<ReportDto> Handle(GetReportQuery request, CancellationToken ct)
    {
        var days = request.To.DayNumber - request.From.DayNumber + 1;
        var fromUtc = BishkekTime.StartOfDayUtc(request.From);
        var toUtc = BishkekTime.StartOfDayUtc(request.To.AddDays(1));
        var previousFromUtc = BishkekTime.StartOfDayUtc(request.From.AddDays(-days));

        var cars = await db.Cars.AsNoTracking()
            .Select(c => new { c.Id, c.PlateNumber, c.Make, c.Model, c.Class })
            .ToListAsync(ct);
        var rentals = await ReportRental.LoadEndedAsync(db, fromUtc, toUtc, ct);
        var previousRentals = await ReportRental.LoadEndedAsync(db, previousFromUtc, fromUtc, ct);

        var signUps = await db.Users.AsNoTracking()
            .Where(u => u.Role == UserRole.Customer && u.CreatedAt >= previousFromUtc && u.CreatedAt < toUtc)
            .Select(u => u.CreatedAt)
            .ToListAsync(ct);

        var debt = await db.Rentals.AsNoTracking()
                       .Where(r => r.PaymentStatus == PaymentStatus.Unpaid)
                       .SumAsync(r => r.TotalPriceTyiyn - r.PaidTyiyn, ct) +
                   await db.Fines.AsNoTracking().Where(f => f.Status == FineStatus.Unpaid).SumAsync(f => f.AmountTyiyn, ct);

        // Fine money moves on its own (charged when issued or paid later), so it is counted when it moved.
        var fineMoney = await db.Payments.AsNoTracking()
            .Where(p => p.FineId != null && p.Succeeded && p.CreatedAt >= previousFromUtc && p.CreatedAt < toUtc &&
                        (p.Kind == PaymentKind.Charge || p.Kind == PaymentKind.Refund))
            .Select(p => new { p.CreatedAt, Amount = p.Kind == PaymentKind.Refund ? -p.AmountTyiyn : p.AmountTyiyn })
            .ToListAsync(ct);

        var periodSeconds = (double)days * 86_400;
        var totals = Totals(rentals, signUps.Count(t => t >= fromUtc), cars.Count, periodSeconds,
            fineMoney.Where(p => p.CreatedAt >= fromUtc).Sum(p => p.Amount));
        var previous = Totals(previousRentals, signUps.Count(t => t < fromUtc), cars.Count, periodSeconds,
            fineMoney.Where(p => p.CreatedAt < fromUtc).Sum(p => p.Amount));

        var completed = rentals.Where(r => r.Status == RentalStatus.Completed).ToList();
        var byDay = Enumerable.Range(0, days).Select(i =>
        {
            var date = request.From.AddDays(i);
            var start = BishkekTime.StartOfDayUtc(date);
            var end = start.AddDays(1);
            var ended = rentals.Where(r => r.EndedAt >= start && r.EndedAt < end).ToList();
            return new ReportDay(date,
                ended.Count(r => r.Status == RentalStatus.Completed),
                ended.Count(r => r.Status == RentalStatus.Cancelled),
                ended.Sum(r => r.Revenue),
                signUps.Count(t => t >= start && t < end));
        }).ToList();

        var hours = new int[24];
        foreach (var r in completed)
            hours[BishkekTime.ToLocal(r.DrivingStartedAt ?? r.ReservedAt).Hour]++;

        var carById = cars.ToDictionary(c => c.Id);
        var classes = cars.GroupBy(c => c.Class).OrderBy(g => g.Key).Select(g =>
        {
            var ids = g.Select(c => c.Id).ToHashSet();
            var trips = completed.Where(r => ids.Contains(r.CarId)).ToList();
            var revenue = rentals.Where(r => ids.Contains(r.CarId)).Sum(r => r.Revenue);
            return new ReportClass(g.Key, g.Count(), trips.Count, revenue,
                trips.Count > 0 ? trips.Sum(r => r.TotalPriceTyiyn) / trips.Count : 0);
        }).ToList();

        var perCar = cars.Select(c =>
        {
            var mine = rentals.Where(r => r.CarId == c.Id).ToList();
            var rented = mine.Sum(r => r.RentedSeconds);
            return new ReportCar(c.Id, c.PlateNumber, $"{c.Make} {c.Model}", c.Class,
                mine.Count(r => r.Status == RentalStatus.Completed), rented, mine.Sum(r => r.Revenue),
                Math.Round(Math.Min(100, rented / periodSeconds * 100), 1));
        }).OrderByDescending(c => c.RevenueTyiyn).ThenByDescending(c => c.Trips).ThenBy(c => c.PlateNumber).ToList();

        return new ReportDto(request.From, request.To, totals, previous, debt, byDay, hours, classes, perCar);
    }

    private static ReportTotals Totals(List<ReportRental> rentals, int newCustomers, int carCount, double periodSeconds,
        long fines)
    {
        var trips = rentals.Where(r => r.Status == RentalStatus.Completed).ToList();
        var rented = rentals.Sum(r => (double)r.RentedSeconds);
        return new ReportTotals(
            trips.Count,
            rentals.Count(r => r.Status == RentalStatus.Cancelled),
            rentals.Sum(r => r.Revenue),
            rentals.Sum(r => r.RefundedTyiyn),
            trips.Count > 0 ? (int)trips.Average(r => r.TripSeconds) : 0,
            trips.Count > 0 ? trips.Sum(r => r.TotalPriceTyiyn) / trips.Count : 0,
            trips.Sum(r => r.DistanceKm),
            newCustomers,
            trips.Select(r => r.UserId).Distinct().Count(),
            carCount == 0 ? 0 : Math.Round(Math.Min(100, rented / (carCount * periodSeconds) * 100), 1),
            fines);
    }
}

// ---- CSV export ----

public record RentalsCsv(string FileName, byte[] Content);

/// <summary>Every rental that ended in the period, one row each, for accounting or a spreadsheet.</summary>
public record ExportRentalsCsvQuery(DateOnly From, DateOnly To) : IRequest<RentalsCsv>;

public class ExportRentalsCsvValidator : AbstractValidator<ExportRentalsCsvQuery>
{
    public ExportRentalsCsvValidator()
    {
        RuleFor(x => x.To).GreaterThanOrEqualTo(x => x.From).WithMessage("The end date is before the start date.");
        RuleFor(x => x).Must(x => x.To.DayNumber - x.From.DayNumber < ReportPeriodValidator.MaxDays)
            .WithMessage($"Choose at most {ReportPeriodValidator.MaxDays} days.");
    }
}

public class ExportRentalsCsvHandler(IApplicationDbContext db) : IRequestHandler<ExportRentalsCsvQuery, RentalsCsv>
{
    public static readonly string[] Header =
    [
        "Rental", "Booked (Bishkek)", "Ended (Bishkek)", "Status", "Cancellation", "Customer phone", "Customer name",
        "Car", "Model", "Class", "Driving min", "Parking min", "Distance km", "Price som", "Paid som",
        "Refunded som", "Payment"
    ];

    public async Task<RentalsCsv> Handle(ExportRentalsCsvQuery request, CancellationToken ct)
    {
        var rentals = await ReportRental.LoadEndedAsync(db,
            BishkekTime.StartOfDayUtc(request.From), BishkekTime.StartOfDayUtc(request.To.AddDays(1)), ct);

        var userIds = rentals.Select(r => r.UserId).Distinct().ToList();
        var users = await db.Users.AsNoTracking().Where(u => userIds.Contains(u.Id))
            .Select(u => new { u.Id, u.PhoneNumber, u.FullName }).ToDictionaryAsync(u => u.Id, ct);
        var cars = await db.Cars.AsNoTracking()
            .Select(c => new { c.Id, c.PlateNumber, c.Make, c.Model, c.Class }).ToDictionaryAsync(c => c.Id, ct);

        var csv = new StringBuilder();
        csv.AppendLine(string.Join(',', Header.Select(Escape)));
        foreach (var r in rentals.OrderBy(r => r.EndedAt))
        {
            var user = users[r.UserId];
            var car = cars[r.CarId];
            string[] row =
            [
                r.Id.ToString(),
                Time(r.ReservedAt),
                Time(r.EndedAt),
                r.Status.ToString(),
                r.CancellationReason?.ToString() ?? "",
                user.PhoneNumber,
                user.FullName ?? "",
                car.PlateNumber,
                $"{car.Make} {car.Model}",
                car.Class.ToString(),
                Minutes(r.DrivingSeconds),
                Minutes(r.ParkingSeconds),
                r.DistanceKm.ToString(CultureInfo.InvariantCulture),
                Som(r.TotalPriceTyiyn),
                Som(r.PaidTyiyn),
                Som(r.RefundedTyiyn),
                r.PaymentStatus.ToString()
            ];
            csv.AppendLine(string.Join(',', row.Select(Escape)));
        }

        // A byte-order mark so Excel opens the Cyrillic names correctly.
        var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv.ToString())).ToArray();
        return new RentalsCsv($"rentals-{request.From:yyyy-MM-dd}-to-{request.To:yyyy-MM-dd}.csv", bytes);
    }

    private static string Time(DateTime utc) =>
        BishkekTime.ToLocal(utc).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    private static string Minutes(int seconds) => (seconds / 60.0).ToString("0.0", CultureInfo.InvariantCulture);

    private static string Som(long tyiyn) => (tyiyn / 100m).ToString("0.00", CultureInfo.InvariantCulture);

    /// <summary>RFC 4180 quoting, plus a leading quote for cells a spreadsheet would run as a formula.</summary>
    public static string Escape(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' && !double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
            value = "'" + value;
        return value.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
    }
}
