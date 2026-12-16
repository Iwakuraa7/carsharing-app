namespace Carsharing.Domain.Payments;

/// <summary>
/// One call to the payment provider and its outcome. The table is an append-only ledger: rows are never
/// changed, so it always shows exactly what was asked of the bank and what the bank answered.
/// </summary>
public class Payment
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? RentalId { get; set; }
    public Guid? CardId { get; set; }
    public PaymentKind Kind { get; set; }
    public bool Succeeded { get; set; }
    public long AmountTyiyn { get; set; }

    /// <summary>The provider's id for the hold / charge / refund (used to capture, release or refund it later).</summary>
    public string? ProviderReference { get; set; }
    public string? Error { get; set; }

    /// <summary>The fine this charge or refund is for. Fine payments have no <see cref="RentalId"/>, so a
    /// rental's own money (captures, charges, refunds) is never mixed with fines.</summary>
    public Guid? FineId { get; set; }

    /// <summary>For a refund: the capture or charge it returns money from.</summary>
    public Guid? RefundOfId { get; set; }

    /// <summary>Operator who made a refund or retried a charge, and why.</summary>
    public Guid? OperatorId { get; set; }
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Money actually taken from the card (captures and charges), before refunds.</summary>
    public bool IsMoneyIn => Succeeded && Kind is PaymentKind.Capture or PaymentKind.Charge;
}

public enum PaymentKind
{
    /// <summary>Deposit blocked on the card when booking.</summary>
    Hold,
    /// <summary>The deposit is unblocked without taking money.</summary>
    Release,
    /// <summary>Money taken from the deposit hold (up to its amount); the rest of the hold is released.</summary>
    Capture,
    /// <summary>Money taken from the card directly (the part above the deposit, or paying a debt).</summary>
    Charge,
    Refund
}

/// <summary>Where a rental's money stands.</summary>
public enum PaymentStatus
{
    /// <summary>No billing (rentals made before payments existed).</summary>
    None,
    /// <summary>The deposit is on hold while the rental runs.</summary>
    Held,
    /// <summary>The rental ended; the price is being taken.</summary>
    Pending,
    Paid,
    /// <summary>The bank refused: the customer owes the rest and can't book until it's paid.</summary>
    Unpaid,
    /// <summary>The rental ended free of charge; the deposit was released.</summary>
    NothingDue
}
