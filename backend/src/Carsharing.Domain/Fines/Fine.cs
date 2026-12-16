using Carsharing.Domain.Common;

namespace Carsharing.Domain.Fines;

/// <summary>
/// Money a customer owes for breaking the rules: a traffic camera ticket during their trip, leaving the car
/// dirty, damage they didn't report... Issued by an operator and charged to the customer's card at once.
/// If the bank refuses, the fine is owed: like an unpaid trip, it blocks booking until paid.
/// </summary>
public class Fine
{
    public const long MaxAmountTyiyn = 10_000_000; // 100 000 som
    public const int MaxDescriptionLength = 500;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>The trip it is for (the one the ticket or the damage happened in).</summary>
    public Guid? RentalId { get; set; }

    /// <summary>The damage report it is for, when the customer is charged for damage.</summary>
    public Guid? DamageReportId { get; set; }

    public FineType Type { get; set; }
    public long AmountTyiyn { get; set; }

    /// <summary>What happened, for the customer.</summary>
    public string Description { get; set; } = "";

    public FineStatus Status { get; set; } = FineStatus.Unpaid;
    public DateTime IssuedAt { get; set; }
    public Guid IssuedById { get; set; }
    public DateTime? PaidAt { get; set; }

    public DateTime? CancelledAt { get; set; }
    public string? CancelReason { get; set; }

    /// <summary>The charge that paid it, so it can be refunded if the fine is cancelled.</summary>
    public string? PaymentReference { get; set; }

    public static Fine Issue(Guid userId, Guid? rentalId, Guid? damageReportId, FineType type, long amountTyiyn,
        string description, Guid operatorId, DateTime now)
    {
        description = description.Trim();
        if (amountTyiyn <= 0) throw new DomainException("The fine must be more than 0 som.");
        if (amountTyiyn > MaxAmountTyiyn) throw new DomainException("The fine is too large.");
        if (description.Length == 0) throw new DomainException("Explain what the fine is for.");
        if (description.Length > MaxDescriptionLength)
            throw new DomainException($"The explanation can be at most {MaxDescriptionLength} characters.");

        return new Fine
        {
            Id = Guid.NewGuid(), UserId = userId, RentalId = rentalId, DamageReportId = damageReportId, Type = type,
            AmountTyiyn = amountTyiyn, Description = description, IssuedById = operatorId, IssuedAt = now
        };
    }

    public void MarkPaid(string paymentReference, DateTime now)
    {
        if (Status != FineStatus.Unpaid) throw new DomainException("This fine is not waiting for payment.");
        Status = FineStatus.Paid;
        PaymentReference = paymentReference;
        PaidAt = now;
    }

    /// <summary>Withdraws the fine. A paid one is refunded by the caller first.</summary>
    public void Cancel(string reason, DateTime now)
    {
        reason = reason.Trim();
        if (Status == FineStatus.Cancelled) throw new DomainException("This fine is already cancelled.");
        if (reason.Length == 0) throw new DomainException("Explain why the fine is cancelled.");
        Status = FineStatus.Cancelled;
        CancelReason = reason.Length > MaxDescriptionLength ? reason[..MaxDescriptionLength] : reason;
        CancelledAt = now;
    }
}

public enum FineType
{
    /// <summary>A speed or red-light camera ticket that arrived for the car during the trip.</summary>
    TrafficTicket,
    /// <summary>Parked where it's not allowed (tow truck, parking ticket).</summary>
    Parking,
    /// <summary>The car was left dirty or someone smoked in it.</summary>
    Cleaning,
    /// <summary>Damage the customer caused and didn't report.</summary>
    Damage,
    /// <summary>Lost documents, keys, fuel card...</summary>
    LostItem,
    Other
}

public enum FineStatus
{
    Unpaid,
    Paid,
    Cancelled
}
