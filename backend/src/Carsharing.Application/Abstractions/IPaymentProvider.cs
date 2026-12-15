namespace Carsharing.Application.Abstractions;

/// <summary>Card hold/charge abstraction. A fake provider is used until a bank integration exists.</summary>
public interface IPaymentProvider
{
    Task<PaymentResult> HoldAsync(Guid userId, long amountTyiyn, CancellationToken ct = default);
    Task<PaymentResult> ChargeAsync(Guid userId, string holdId, long amountTyiyn, CancellationToken ct = default);
    Task<PaymentResult> ReleaseHoldAsync(string holdId, CancellationToken ct = default);
}

public record PaymentResult(bool Success, string? TransactionId = null, string? Error = null);
