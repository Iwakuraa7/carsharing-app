using Carsharing.Application.Abstractions;

namespace Carsharing.Infrastructure.Payments;

/// <summary>Always-succeeding payment provider for development and demos.</summary>
public class FakePaymentProvider : IPaymentProvider
{
    public Task<PaymentResult> HoldAsync(Guid userId, long amountTyiyn, CancellationToken ct = default)
        => Task.FromResult(new PaymentResult(true, $"hold_{Guid.NewGuid():N}"));

    public Task<PaymentResult> ChargeAsync(Guid userId, string holdId, long amountTyiyn, CancellationToken ct = default)
        => Task.FromResult(new PaymentResult(true, $"charge_{Guid.NewGuid():N}"));

    public Task<PaymentResult> ReleaseHoldAsync(string holdId, CancellationToken ct = default)
        => Task.FromResult(new PaymentResult(true, holdId));
}
