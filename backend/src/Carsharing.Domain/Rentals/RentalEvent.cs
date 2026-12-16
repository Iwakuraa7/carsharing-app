namespace Carsharing.Domain.Rentals;

/// <summary>
/// One step of a rental, in order: the timeline operators look at when a customer disputes a trip.
/// Written by the <see cref="Rental"/> methods themselves, so it can't drift from what really happened.
/// </summary>
public class RentalEvent
{
    public Guid Id { get; set; }
    public Guid RentalId { get; set; }
    public RentalEventType Type { get; set; }
    public RentalActor Actor { get; set; }
    public DateTime At { get; set; }

    /// <summary>Where the car was, when known at that step.</summary>
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    /// <summary>The car's odometer at that step, when known.</summary>
    public int? OdometerKm { get; set; }
}

public enum RentalEventType
{
    Reserved,
    InspectionStarted,
    DrivingStarted,
    Parked,
    DrivingResumed,
    Completed,
    Cancelled
}

/// <summary>Who caused a step.</summary>
public enum RentalActor
{
    Customer,
    Operator,
    /// <summary>A background job, e.g. the reservation ran out.</summary>
    System
}
