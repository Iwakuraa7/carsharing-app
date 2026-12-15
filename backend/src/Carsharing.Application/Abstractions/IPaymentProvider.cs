namespace Carsharing.Application.Abstractions;

/// <summary>
/// The bank / payment processor. <c>FakePaymentProvider</c> stands in until a real one (e.g. a Kyrgyz acquiring
/// bank or a processor with Elcart support) is connected.
/// Calls that move money take an idempotency key: repeating a call with the same key (after a timeout or a
/// crash) must not take the money twice.
/// </summary>
public interface IPaymentProvider
{
    /// <summary>Checks the card with the bank and returns a token to charge it later.</summary>
    Task<CardTokenResult> AddCardAsync(CardDetails card, CancellationToken ct = default);

    /// <summary>Blocks <paramref name="amountTyiyn"/> on the card without taking it.</summary>
    Task<PaymentResult> HoldAsync(string cardToken, long amountTyiyn, string idempotencyKey, CancellationToken ct = default);

    /// <summary>Takes <paramref name="amountTyiyn"/> (at most the held amount) from a hold and releases the rest.</summary>
    Task<PaymentResult> CaptureAsync(string holdReference, long amountTyiyn, string idempotencyKey, CancellationToken ct = default);

    /// <summary>Unblocks a hold without taking money.</summary>
    Task<PaymentResult> ReleaseAsync(string holdReference, CancellationToken ct = default);

    /// <summary>Takes money from the card directly, without a hold.</summary>
    Task<PaymentResult> ChargeAsync(string cardToken, long amountTyiyn, string idempotencyKey, CancellationToken ct = default);

    /// <summary>Returns money from an earlier capture or charge.</summary>
    Task<PaymentResult> RefundAsync(string paymentReference, long amountTyiyn, string idempotencyKey, CancellationToken ct = default);
}

/// <summary>Card data on its way to the provider. It is never stored or logged by us.</summary>
public record CardDetails(string Number, int ExpMonth, int ExpYear, string Cvc)
{
    public override string ToString() => "CardDetails { *** }";
}

public record CardTokenResult(bool Success, string? Token = null, string? Brand = null, string? Last4 = null, string? Error = null);

public record PaymentResult(bool Success, string? Reference = null, string? Error = null);
