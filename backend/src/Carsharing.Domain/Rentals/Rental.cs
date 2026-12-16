using Carsharing.Domain.Cars;
using Carsharing.Domain.Common;
using Carsharing.Domain.Payments;
using NetTopologySuite.Geometries;

namespace Carsharing.Domain.Rentals;

/// <summary>
/// One trip, from reservation to the end. The state machine:
/// <code>
/// Reserved ──► Inspection ──► Driving ⇄ Parked ──► Completed
///    │              │
///    └──────────────┴──► Cancelled (by the customer, or Reserved expires)
/// </code>
/// Time is metered per phase: the free reservation is never billed, inspection is billed at the parking
/// rate after its free minutes, driving and parking at their own per-minute rates.
/// Rates are copied from the tariff when the car is reserved, so a price change never affects a running trip.
/// The car's status follows the rental (Reserved / InRental / Available). Commands to the car itself
/// (unlock, engine) are sent by the application layer, which only calls these methods once they succeed.
/// </summary>
public class Rental
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid CarId { get; set; }
    public RentalStatus Status { get; set; } = RentalStatus.Reserved;

    public DateTime ReservedAt { get; set; }
    public DateTime ReservationExpiresAt { get; set; }
    public DateTime? InspectionStartedAt { get; set; }
    public DateTime? DrivingStartedAt { get; set; }
    public DateTime? EndedAt { get; set; }

    /// <summary>When the current phase (Inspection / Driving / Parked) began.</summary>
    public DateTime? PhaseStartedAt { get; set; }

    /// <summary>When the customer was told the free reservation is about to run out (sent once).</summary>
    public DateTime? ReminderSentAt { get; set; }

    /// <summary>The timeline. Loaded only when needed; new steps are added (and saved) without loading it.</summary>
    public List<RentalEvent> Events { get; set; } = [];

    // Seconds spent in each phase, not counting the phase in progress.
    public int InspectionSeconds { get; set; }
    public int DrivingSeconds { get; set; }
    public int ParkingSeconds { get; set; }

    // Tariff snapshot.
    public long DrivingRateTyiynPerMinute { get; set; }
    public long ParkingRateTyiynPerMinute { get; set; }
    public int FreeInspectionMinutes { get; set; }

    public int? StartOdometerKm { get; set; }
    public int? EndOdometerKm { get; set; }
    public Point? StartLocation { get; set; }
    public Point? EndLocation { get; set; }

    /// <summary>Final price in tyiyn (1/100 som), set when the rental ends.</summary>
    public long TotalPriceTyiyn { get; set; }

    public CancellationReason? CancellationReason { get; set; }

    // ---- Billing ----

    public Guid? PaymentCardId { get; set; }

    /// <summary>The card as shown on receipts ("Visa •• 4242"), copied when booking.</summary>
    public string? PaymentCardLabel { get; set; }
    public string? DepositHoldReference { get; set; }
    public long DepositTyiyn { get; set; }
    public PaymentStatus PaymentStatus { get; set; } = PaymentStatus.None;

    /// <summary>Taken from the card so far (captures and charges), before refunds.</summary>
    public long PaidTyiyn { get; set; }
    public long RefundedTyiyn { get; set; }

    /// <summary>What the customer still owes for this rental.</summary>
    public long AmountDueTyiyn => PaymentStatus == PaymentStatus.Unpaid ? Math.Max(0, TotalPriceTyiyn - PaidTyiyn) : 0;

    public long RefundableTyiyn => PaidTyiyn - RefundedTyiyn;

    public bool IsActive => Status is RentalStatus.Reserved or RentalStatus.Inspection
        or RentalStatus.Driving or RentalStatus.Parked;

    public static readonly RentalStatus[] ActiveStatuses =
        [RentalStatus.Reserved, RentalStatus.Inspection, RentalStatus.Driving, RentalStatus.Parked];

    /// <summary>Books a free car for <paramref name="tariff"/>.FreeReservationMinutes.</summary>
    public static Rental Reserve(Guid userId, Car car, Tariff tariff, DateTime now, Guid? id = null)
    {
        if (car.Status != CarStatus.Available)
            throw new DomainException("This car is no longer available.");

        car.Status = CarStatus.Reserved;
        var rental = new Rental
        {
            Id = id ?? Guid.NewGuid(),
            UserId = userId,
            CarId = car.Id,
            Status = RentalStatus.Reserved,
            ReservedAt = now,
            ReservationExpiresAt = now.AddMinutes(tariff.FreeReservationMinutes),
            DrivingRateTyiynPerMinute = tariff.DrivingRateTyiynPerMinute,
            ParkingRateTyiynPerMinute = tariff.ParkingRateTyiynPerMinute,
            FreeInspectionMinutes = tariff.FreeInspectionMinutes
        };
        rental.Record(RentalEventType.Reserved, RentalActor.Customer, now, car);
        return rental;
    }

    /// <summary>The customer is at the car: doors are unlocked and they check it for damage.</summary>
    public void StartInspection(Car car, DateTime now)
    {
        Require(RentalStatus.Reserved, "The inspection can only start from a reservation.");
        if (now >= ReservationExpiresAt)
            throw new DomainException("The reservation has expired.");

        Status = RentalStatus.Inspection;
        InspectionStartedAt = now;
        PhaseStartedAt = now;
        StartOdometerKm = car.OdometerKm;
        StartLocation = car.Location.Copy() as Point;
        car.Status = CarStatus.InRental;
        Record(RentalEventType.InspectionStarted, RentalActor.Customer, now, car);
    }

    /// <summary>Starts the trip after the inspection, or continues it after parking.</summary>
    public void Drive(DateTime now)
    {
        if (Status is not (RentalStatus.Inspection or RentalStatus.Parked))
            throw new DomainException(Status == RentalStatus.Reserved
                ? "Inspect the car before driving."
                : "The trip is not paused.");

        ClosePhase(now);
        Record(DrivingStartedAt is null ? RentalEventType.DrivingStarted : RentalEventType.DrivingResumed,
            RentalActor.Customer, now);
        DrivingStartedAt ??= now;
        Status = RentalStatus.Driving;
        PhaseStartedAt = now;
    }

    /// <summary>Pauses the trip: engine off, doors locked, billed at the parking rate.</summary>
    public void Park(DateTime now)
    {
        Require(RentalStatus.Driving, "Only a car that is being driven can be parked.");
        ClosePhase(now);
        Status = RentalStatus.Parked;
        PhaseStartedAt = now;
        Record(RentalEventType.Parked, RentalActor.Customer, now);
    }

    /// <summary>Ends the trip. Whether the car is parked in an allowed place is checked by the caller.</summary>
    public void Complete(Car car, DateTime now, RentalActor by = RentalActor.Customer)
    {
        if (Status is not (RentalStatus.Driving or RentalStatus.Parked))
            throw new DomainException("Only a started trip can be finished.");

        End(car, now);
        Status = RentalStatus.Completed;
        Record(RentalEventType.Completed, by, now, car);
    }

    /// <summary>Cancels before the trip starts. An overlong inspection is still billed.</summary>
    public void Cancel(Car car, CancellationReason reason, DateTime now)
    {
        if (Status is not (RentalStatus.Reserved or RentalStatus.Inspection))
            throw new DomainException("A started trip can't be cancelled; finish it instead.");

        End(car, now);
        Status = RentalStatus.Cancelled;
        CancellationReason = reason;
        Record(RentalEventType.Cancelled, reason switch
        {
            Rentals.CancellationReason.ByOperator => RentalActor.Operator,
            Rentals.CancellationReason.ReservationExpired => RentalActor.System,
            _ => RentalActor.Customer
        }, now, car);
    }

    public bool IsReservationExpired(DateTime now) => Status == RentalStatus.Reserved && now >= ReservationExpiresAt;

    /// <summary>True once, when a reservation is within <paramref name="before"/> of running out.</summary>
    public bool NeedsExpiryReminder(DateTime now, TimeSpan before) =>
        Status == RentalStatus.Reserved && ReminderSentAt is null && now < ReservationExpiresAt &&
        ReservationExpiresAt - now <= before;

    // ---- Billing ----

    /// <summary>Records the deposit blocked on the customer's card when booking.</summary>
    public void AttachDeposit(Guid cardId, string cardLabel, string holdReference, long amountTyiyn)
    {
        PaymentCardId = cardId;
        PaymentCardLabel = cardLabel;
        DepositHoldReference = holdReference;
        DepositTyiyn = amountTyiyn;
        PaymentStatus = PaymentStatus.Held;
    }

    /// <summary>Money was taken from the card for this rental.</summary>
    public void RecordPayment(long amountTyiyn)
    {
        if (amountTyiyn <= 0) throw new DomainException("A payment must be positive.");
        PaidTyiyn += amountTyiyn;
    }

    /// <summary>Called once the provider has answered: either everything is paid, or the rest is a debt.</summary>
    public void FinishSettlement()
    {
        if (PaymentStatus is not (PaymentStatus.Pending or PaymentStatus.Unpaid))
            throw new DomainException("This rental isn't waiting for payment.");

        PaymentStatus = TotalPriceTyiyn == 0 ? PaymentStatus.NothingDue
            : PaidTyiyn >= TotalPriceTyiyn ? PaymentStatus.Paid
            : PaymentStatus.Unpaid;
    }

    public void RecordRefund(long amountTyiyn)
    {
        if (amountTyiyn <= 0 || amountTyiyn > RefundableTyiyn)
            throw new DomainException("The refund is larger than what was paid.");
        RefundedTyiyn += amountTyiyn;
    }

    // ---- Metering ----

    public int InspectionSecondsAt(DateTime now) => InspectionSeconds + Current(RentalStatus.Inspection, now);
    public int DrivingSecondsAt(DateTime now) => DrivingSeconds + Current(RentalStatus.Driving, now);
    public int ParkingSecondsAt(DateTime now) => ParkingSeconds + Current(RentalStatus.Parked, now);

    /// <summary>Price so far (the final price once ended), prorated by the second, rounded to whole tyiyn.</summary>
    public long PriceAt(DateTime now)
    {
        if (!IsActive) return TotalPriceTyiyn;

        var billableInspection = Math.Max(0, InspectionSecondsAt(now) - FreeInspectionMinutes * 60);
        var tyiynTimesSeconds =
            (long)DrivingSecondsAt(now) * DrivingRateTyiynPerMinute +
            ((long)ParkingSecondsAt(now) + billableInspection) * ParkingRateTyiynPerMinute;

        return (tyiynTimesSeconds + 30) / 60; // per-minute rates, per-second billing
    }

    private void End(Car car, DateTime now)
    {
        TotalPriceTyiyn = PriceAt(now); // before ClosePhase: PriceAt only bills while active
        ClosePhase(now);
        PhaseStartedAt = null;
        EndedAt = now;
        if (InspectionStartedAt is not null)
        {
            EndOdometerKm = car.OdometerKm;
            EndLocation = car.Location.Copy() as Point;
        }
        if (car.Status is CarStatus.Reserved or CarStatus.InRental) car.Status = CarStatus.Available;
        if (PaymentStatus == PaymentStatus.Held) PaymentStatus = PaymentStatus.Pending; // the price is known now
    }

    private void ClosePhase(DateTime now)
    {
        var seconds = PhaseStartedAt is { } started ? Math.Max(0, (int)(now - started).TotalSeconds) : 0;
        switch (Status)
        {
            case RentalStatus.Inspection: InspectionSeconds += seconds; break;
            case RentalStatus.Driving: DrivingSeconds += seconds; break;
            case RentalStatus.Parked: ParkingSeconds += seconds; break;
        }
    }

    private int Current(RentalStatus phase, DateTime now) =>
        Status == phase && PhaseStartedAt is { } started ? Math.Max(0, (int)(now - started).TotalSeconds) : 0;

    private void Record(RentalEventType type, RentalActor actor, DateTime at, Car? car = null) =>
        Events.Add(new RentalEvent
        {
            Id = Guid.NewGuid(),
            RentalId = Id,
            Type = type,
            Actor = actor,
            At = at,
            Latitude = car?.Latitude,
            Longitude = car?.Longitude,
            OdometerKm = car?.OdometerKm
        });

    private void Require(RentalStatus expected, string message)
    {
        if (Status != expected) throw new DomainException(message);
    }
}

public enum RentalStatus
{
    Reserved,
    Inspection,
    Driving,
    Parked,
    Completed,
    Cancelled
}

public enum CancellationReason
{
    ByCustomer,
    ReservationExpired,
    ByOperator
}

/// <summary>Prices for one car class. Money is in tyiyn (1 som = 100 tyiyn).</summary>
public record Tariff(
    long DrivingRateTyiynPerMinute,
    long ParkingRateTyiynPerMinute,
    int FreeReservationMinutes,
    int FreeInspectionMinutes);
