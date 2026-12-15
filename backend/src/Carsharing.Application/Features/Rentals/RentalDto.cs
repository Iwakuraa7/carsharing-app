using Carsharing.Domain.Cars;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;

namespace Carsharing.Application.Features.Rentals;

public record RentalCarDto(
    Guid Id,
    string PlateNumber,
    string Make,
    string Model,
    string Color,
    CarClass Class,
    bool IsElectric,
    int EnergyLevel,
    int EstimatedRangeKm,
    double Latitude,
    double Longitude)
{
    public static RentalCarDto From(Car c) => new(c.Id, c.PlateNumber, c.Make, c.Model, c.Color, c.Class,
        c.IsElectric, c.EnergyLevel, c.EstimatedRangeKm, c.Latitude, c.Longitude);
}

/// <summary>
/// A rental as the customer sees it. Seconds and price are calculated at <see cref="ServerTime"/>;
/// the app keeps the timers running locally between refreshes.
/// </summary>
public record RentalDto(
    Guid Id,
    RentalStatus Status,
    RentalCarDto Car,
    DateTime ReservedAt,
    DateTime ReservationExpiresAt,
    DateTime? InspectionStartedAt,
    DateTime? FreeInspectionEndsAt,
    DateTime? DrivingStartedAt,
    DateTime? PhaseStartedAt,
    DateTime? EndedAt,
    int InspectionSeconds,
    int DrivingSeconds,
    int ParkingSeconds,
    long DrivingRateTyiynPerMinute,
    long ParkingRateTyiynPerMinute,
    int FreeInspectionMinutes,
    long PriceTyiyn,
    int? DistanceKm,
    CancellationReason? CancellationReason,
    RentalPaymentDto Payment,
    DateTime ServerTime)
{
    public static RentalDto From(Rental r, Car car, DateTime now) => new(
        r.Id, r.Status, RentalCarDto.From(car),
        r.ReservedAt, r.ReservationExpiresAt,
        r.InspectionStartedAt, r.InspectionStartedAt?.AddMinutes(r.FreeInspectionMinutes),
        r.DrivingStartedAt, r.PhaseStartedAt, r.EndedAt,
        r.InspectionSecondsAt(now), r.DrivingSecondsAt(now), r.ParkingSecondsAt(now),
        r.DrivingRateTyiynPerMinute, r.ParkingRateTyiynPerMinute, r.FreeInspectionMinutes,
        r.PriceAt(now),
        r.StartOdometerKm is { } start ? Math.Max(0, (r.EndOdometerKm ?? car.OdometerKm) - start) : null,
        r.CancellationReason,
        RentalPaymentDto.From(r),
        now);
}

/// <summary>Where the rental's money stands: the deposit while it runs, then what was taken or is still owed.</summary>
public record RentalPaymentDto(
    PaymentStatus Status,
    string? CardLabel,
    long DepositTyiyn,
    long PaidTyiyn,
    long RefundedTyiyn,
    long AmountDueTyiyn)
{
    public static RentalPaymentDto From(Rental r) =>
        new(r.PaymentStatus, r.PaymentCardLabel, r.DepositTyiyn, r.PaidTyiyn, r.RefundedTyiyn, r.AmountDueTyiyn);
}