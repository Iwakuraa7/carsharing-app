namespace Carsharing.Domain.Payments;

/// <summary>
/// A customer's bank card. The card number itself never reaches our database: the payment provider turns it
/// into <see cref="ProviderToken"/>, and we keep only what is needed to show the card ("Visa •• 4242").
/// Removed cards are kept (with <see cref="RemovedAt"/>) because past payments point to them.
/// </summary>
public class PaymentCard
{
    public const int MaxCardsPerUser = 5;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string ProviderToken { get; set; } = string.Empty;
    public string Brand { get; set; } = string.Empty;
    public string Last4 { get; set; } = string.Empty;
    public int ExpMonth { get; set; }
    public int ExpYear { get; set; }
    public bool IsDefault { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? RemovedAt { get; set; }

    public string Label => $"{Brand} •• {Last4}";

    /// <summary>A card is valid until the end of its expiry month.</summary>
    public bool IsExpiredAt(DateTime now) => IsExpired(ExpMonth, ExpYear, now);

    public static bool IsExpired(int month, int year, DateTime now) =>
        year < now.Year || (year == now.Year && month < now.Month);
}
