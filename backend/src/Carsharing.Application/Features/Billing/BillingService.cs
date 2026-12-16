using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Notifications;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Carsharing.Application.Features.Billing;

/// <summary>
/// Money for rentals:
/// <list type="number">
/// <item>Booking blocks a deposit on the customer's default card (<see cref="PlaceDepositAsync"/>).</item>
/// <item>When the rental ends, the price is captured from the deposit and the rest of the hold is released;
/// a price above the deposit is charged to the card separately (<see cref="SettleAsync"/>).</item>
/// <item>If the bank refuses, the rental is <see cref="PaymentStatus.Unpaid"/>: a debt that blocks new bookings
/// until the customer pays it (<see cref="PayDebtAsync"/>).</item>
/// </list>
/// Every call to the provider is written to the <see cref="Payment"/> ledger, successful or not.
/// The rental's state change is saved before any money moves, so a crash in between leaves the rental
/// <see cref="PaymentStatus.Pending"/> and a background job finishes the settlement.
/// </summary>
public class BillingService(
    IApplicationDbContext db,
    IPaymentProvider provider,
    TimeProvider clock,
    IOptions<RentalSettings> settings,
    IPushNotifications push,
    ILogger<BillingService> logger)
{
    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Refuses to book while an earlier trip or a fine is unpaid.</summary>
    public async Task EnsureNoDebtAsync(Guid userId, CancellationToken ct)
    {
        var due = await db.Rentals
            .Where(r => r.UserId == userId && r.PaymentStatus == PaymentStatus.Unpaid)
            .SumAsync(r => r.TotalPriceTyiyn - r.PaidTyiyn, ct);
        if (due > 0)
            throw new PaymentRequiredException(
                $"You have an unpaid trip ({Money.Format(due)}). Pay for it in Account → Payment to book again.",
                "unpaid_trip");

        var fines = await db.Fines
            .Where(f => f.UserId == userId && f.Status == FineStatus.Unpaid)
            .SumAsync(f => f.AmountTyiyn, ct);
        if (fines > 0)
            throw new PaymentRequiredException(
                $"You have an unpaid fine ({Money.Format(fines)}). Pay it in Account → Payment to book again.",
                "unpaid_fine");
    }

    public async Task<PaymentCard?> DefaultCardAsync(Guid userId, CancellationToken ct) =>
        await db.PaymentCards
            .Where(c => c.UserId == userId && c.RemovedAt == null)
            .OrderByDescending(c => c.IsDefault)
            .ThenByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Blocks the deposit for a rental that is about to be created (it is not in the database yet).
    /// A refusal is saved to the ledger and turned into a 402.
    /// </summary>
    public async Task<(PaymentCard Card, string HoldReference, long Amount)> PlaceDepositAsync(
        Guid userId, Guid rentalId, CancellationToken ct)
    {
        var card = await DefaultCardAsync(userId, ct)
                   ?? throw new PaymentRequiredException("Add a bank card to book a car.", "no_card");
        if (card.IsExpiredAt(Now))
            throw new PaymentRequiredException($"Your card {card.Label} has expired. Add another card.", "card_expired");

        var amount = settings.Value.DepositTyiyn;
        var result = await provider.HoldAsync(card.ProviderToken, amount, $"{rentalId}:hold", ct);
        if (!result.Success)
        {
            // The rental won't exist, so the refused hold is logged without it.
            Log(userId, null, card.Id, PaymentKind.Hold, amount, result);
            await db.SaveChangesAsync(ct);
            throw new PaymentRequiredException(
                $"The bank didn't accept the {Money.Format(amount)} deposit on {card.Label}: {result.Error} Try another card.",
                "card_declined");
        }

        Log(userId, rentalId, card.Id, PaymentKind.Hold, amount, result);
        return (card, result.Reference!, amount);
    }

    /// <summary>
    /// Unblocks a deposit whose rental could not be saved (someone else booked the car first).
    /// The failed booking's unsaved changes are dropped; the hold and its release are logged without a rental.
    /// </summary>
    public async Task ReleaseUnusedDepositAsync(Guid userId, Guid cardId, string holdReference, long amount)
    {
        db.ChangeTracker.Clear();
        Log(userId, null, cardId, PaymentKind.Hold, amount, new PaymentResult(true, holdReference)).Note =
            "Booking failed; deposit released";
        var result = await provider.ReleaseAsync(holdReference);
        Log(userId, null, cardId, PaymentKind.Release, amount, result);
        await db.SaveChangesAsync();
    }

    /// <summary>Takes the final price for an ended rental. Does nothing unless it is waiting for payment.</summary>
    public async Task SettleAsync(Rental rental, CancellationToken ct)
    {
        if (rental.PaymentStatus != PaymentStatus.Pending) return;

        var total = rental.TotalPriceTyiyn;
        var hold = rental.DepositHoldReference!;
        if (total == 0)
        {
            await ReleaseAsync(rental, ct);
        }
        else
        {
            var fromDeposit = Math.Min(total, rental.DepositTyiyn);
            var capture = await provider.CaptureAsync(hold, fromDeposit, $"{rental.Id}:capture", ct);
            Log(rental.UserId, rental.Id, rental.PaymentCardId, PaymentKind.Capture, fromDeposit, capture);
            if (capture.Success)
                rental.RecordPayment(fromDeposit);
            else
                await ReleaseAsync(rental, ct); // don't leave the money blocked; try the card directly below

            var rest = total - rental.PaidTyiyn;
            if (rest > 0 && await CardOfAsync(rental, ct) is { } card)
            {
                var charge = await provider.ChargeAsync(card.ProviderToken, rest, $"{rental.Id}:charge", ct);
                Log(rental.UserId, rental.Id, card.Id, PaymentKind.Charge, rest, charge);
                if (charge.Success) rental.RecordPayment(rest);
            }
        }

        rental.FinishSettlement();
        await db.SaveChangesAsync(ct);
        if (rental.PaymentStatus == PaymentStatus.Unpaid) push.Enqueue(rental.UserId, Notices.PaymentFailed(rental));
    }

    /// <summary>
    /// Settles right after a rental ended, without failing the request: the trip has ended either way.
    /// If the bank is unreachable the rental stays Pending and <c>SettlePendingPaymentsCommand</c> retries it.
    /// </summary>
    /// <returns>False if it failed; the caller's other tracked changes were dropped then.</returns>
    public async Task<bool> TrySettleAsync(Rental rental, CancellationToken ct)
    {
        try
        {
            await SettleAsync(rental, ct);
            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Settling rental {RentalId} failed; it will be retried", rental.Id);
            db.ChangeTracker.Clear();
            return false;
        }
    }

    /// <summary>The customer (or an operator) pays what is still owed for a rental.</summary>
    public async Task PayDebtAsync(Rental rental, PaymentCard card, Guid? operatorId, CancellationToken ct)
    {
        var due = rental.AmountDueTyiyn;
        if (due == 0) throw new ConflictException("Nothing is owed for this trip.");
        if (card.IsExpiredAt(Now))
            throw new PaymentRequiredException($"Your card {card.Label} has expired. Add another card.", "card_expired");

        // A new key for each attempt: the same card may work later (money was topped up).
        var result = await provider.ChargeAsync(card.ProviderToken, due, $"{rental.Id}:debt:{Guid.NewGuid():N}", ct);
        var payment = Log(rental.UserId, rental.Id, card.Id, PaymentKind.Charge, due, result);
        payment.OperatorId = operatorId;
        if (operatorId is not null) payment.Note = "Charge retried by an operator";

        if (result.Success)
        {
            rental.RecordPayment(due);
            rental.FinishSettlement();
        }
        await db.SaveChangesAsync(ct);

        if (!result.Success)
            throw new PaymentRequiredException($"{card.Label}: {result.Error}", "card_declined");
    }

    /// <summary>Returns money to the customer, spread over the rental's captures and charges, newest first.</summary>
    public async Task RefundAsync(Rental rental, long amount, string reason, Guid operatorId, CancellationToken ct)
    {
        if (amount <= 0 || amount > rental.RefundableTyiyn)
            throw new ConflictException($"You can refund at most {Money.Format(rental.RefundableTyiyn)}.");

        var ledger = await db.Payments.Where(p => p.RentalId == rental.Id && p.Succeeded).ToListAsync(ct);
        var sources = ledger
            .Where(p => p.IsMoneyIn)
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => (Payment: p, Left: p.AmountTyiyn - ledger
                .Where(r => r.Kind == PaymentKind.Refund && r.RefundOfId == p.Id)
                .Sum(r => r.AmountTyiyn)))
            .Where(x => x.Left > 0);

        var remaining = amount;
        string? error = null;
        foreach (var (source, left) in sources)
        {
            if (remaining == 0) break;
            var part = Math.Min(left, remaining);
            var result = await provider.RefundAsync(source.ProviderReference!, part, $"{source.Id}:refund:{Guid.NewGuid():N}", ct);
            var refund = Log(rental.UserId, rental.Id, source.CardId, PaymentKind.Refund, part, result);
            refund.RefundOfId = source.Id;
            refund.OperatorId = operatorId;
            refund.Note = reason;
            if (!result.Success)
            {
                error = result.Error;
                break;
            }
            rental.RecordRefund(part);
            remaining -= part;
        }

        await db.SaveChangesAsync(ct);
        if (amount - remaining > 0) push.Enqueue(rental.UserId, Notices.Refunded(rental, amount - remaining));
        if (error is not null)
            throw new ConflictException($"The bank refused the refund: {error} {Money.Format(amount - remaining)} was refunded.");
    }

    /// <summary>
    /// Charges a fine to <paramref name="card"/>. A refusal is logged and leaves the fine unpaid (it then blocks
    /// booking); the caller decides whether that is an error. Saves either way.
    /// </summary>
    /// <returns>Whether the fine is now paid, and the bank's answer if not.</returns>
    public async Task<(bool Paid, string? Error)> ChargeFineAsync(Fine fine, PaymentCard card, Guid? operatorId,
        CancellationToken ct)
    {
        if (fine.Status != FineStatus.Unpaid) throw new ConflictException("This fine is not waiting for payment.");
        if (card.IsExpiredAt(Now))
        {
            await db.SaveChangesAsync(ct);
            return (false, $"The card {card.Label} has expired.");
        }

        var result = await provider.ChargeAsync(card.ProviderToken, fine.AmountTyiyn, $"{fine.Id}:fine:{Guid.NewGuid():N}", ct);
        var payment = Log(fine.UserId, null, card.Id, PaymentKind.Charge, fine.AmountTyiyn, result);
        payment.FineId = fine.Id;
        payment.OperatorId = operatorId;
        payment.Note = Truncate($"Fine: {fine.Description}", 300);
        if (result.Success) fine.MarkPaid(result.Reference!, Now);

        await db.SaveChangesAsync(ct);
        return (result.Success, result.Error);
    }

    /// <summary>Gives back the money of a paid fine that is being cancelled. Throws if the bank refuses.</summary>
    public async Task RefundFineAsync(Fine fine, string reason, Guid operatorId, CancellationToken ct)
    {
        var charge = await db.Payments.FirstOrDefaultAsync(p =>
            p.FineId == fine.Id && p.Succeeded && p.Kind == PaymentKind.Charge && p.ProviderReference == fine.PaymentReference, ct);
        if (charge is null) throw new ConflictException("The payment of this fine was not found.");

        var result = await provider.RefundAsync(charge.ProviderReference!, fine.AmountTyiyn, $"{charge.Id}:refund:{Guid.NewGuid():N}", ct);
        var refund = Log(fine.UserId, null, charge.CardId, PaymentKind.Refund, fine.AmountTyiyn, result);
        refund.FineId = fine.Id;
        refund.RefundOfId = charge.Id;
        refund.OperatorId = operatorId;
        refund.Note = Truncate(reason, 300);
        if (!result.Success)
        {
            await db.SaveChangesAsync(ct);
            throw new ConflictException($"The bank refused the refund: {result.Error}");
        }
    }

    private static string Truncate(string text, int max) => text.Length > max ? text[..max] : text;

    private async Task ReleaseAsync(Rental rental, CancellationToken ct)
    {
        var result = await provider.ReleaseAsync(rental.DepositHoldReference!, ct);
        Log(rental.UserId, rental.Id, rental.PaymentCardId, PaymentKind.Release, rental.DepositTyiyn, result);
    }

    /// <summary>The rental's card, even if the customer has removed it since (the token still works at the bank).</summary>
    private async Task<PaymentCard?> CardOfAsync(Rental rental, CancellationToken ct) =>
        rental.PaymentCardId is { } id ? await db.PaymentCards.FirstOrDefaultAsync(c => c.Id == id, ct) : null;

    private Payment Log(Guid userId, Guid? rentalId, Guid? cardId, PaymentKind kind, long amount, PaymentResult result)
    {
        var payment = new Payment
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            RentalId = rentalId,
            CardId = cardId,
            Kind = kind,
            Succeeded = result.Success,
            AmountTyiyn = amount,
            ProviderReference = result.Reference,
            Error = result.Error is { } e && e.Length > 300 ? e[..300] : result.Error,
            CreatedAt = Now
        };
        db.Payments.Add(payment);
        return payment;
    }
}
