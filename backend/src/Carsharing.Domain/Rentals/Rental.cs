namespace Carsharing.Domain.Rentals;

public class Rental
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid CarId { get; set; }
    public RentalStatus Status { get; set; } = RentalStatus.Reserved;

    public DateTime ReservedAt { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? EndedAt { get; set; }

    public int? StartOdometerKm { get; set; }
    public int? EndOdometerKm { get; set; }

    /// <summary>Total price in tyiyn (1/100 som) to avoid floating point money.</summary>
    public long TotalPriceTyiyn { get; set; }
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
