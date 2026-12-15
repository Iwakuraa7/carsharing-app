namespace Carsharing.Domain.Users;

/// <summary>A one-time sign-in code sent by SMS. Only a hash of the code is stored.</summary>
public class OtpCode
{
    public Guid Id { get; set; }
    public string PhoneNumber { get; set; } = string.Empty;
    public string CodeHash { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public int FailedAttempts { get; set; }
    public DateTime? ConsumedAt { get; set; }

    public bool IsUsable(DateTime now, int maxAttempts) =>
        ConsumedAt is null && now < ExpiresAt && FailedAttempts < maxAttempts;
}
