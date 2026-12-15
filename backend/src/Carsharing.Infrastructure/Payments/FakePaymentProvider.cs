using System.Collections.Concurrent;
using Carsharing.Application.Abstractions;

namespace Carsharing.Infrastructure.Payments;

/// <summary>
/// A pretend bank for development and demos. No money moves. Test card numbers choose what happens
/// (any expiry date in the future, any CVC):
/// <list type="table">
/// <item><term>4242 4242 4242 4242, 5555 5555 5555 4444, 9417 0000 0000 0008</term><description>always work (Visa, Mastercard, Elcart)</description></item>
/// <item><term>4000 0000 0000 0002</term><description>declined when the card is added</description></item>
/// <item><term>4000 0000 0000 9995</term><description>added, but has no money: the booking deposit is refused</description></item>
/// <item><term>4000 0000 0000 0341</term><description>added and the deposit works, but taking the money at the end of the trip fails (to try out debts)</description></item>
/// </list>
/// Any other number that passes the Luhn check works.
/// The behaviour and amount are written into the tokens and references, so nothing is lost when the API restarts.
/// </summary>
public class FakePaymentProvider : IPaymentProvider
{
    private const string Ok = "ok", NoFunds = "nofunds", FailCapture = "failcapture";

    private readonly ConcurrentDictionary<string, PaymentResult> _byIdempotencyKey = new();

    public Task<CardTokenResult> AddCardAsync(CardDetails card, CancellationToken ct = default)
    {
        var number = new string(card.Number.Where(char.IsDigit).ToArray());
        if (!PassesLuhn(number))
            return Task.FromResult(new CardTokenResult(false, Error: "The card number is not valid."));

        var behaviour = number switch
        {
            "4000000000000002" => null,
            "4000000000009995" => NoFunds,
            "4000000000000341" => FailCapture,
            _ => Ok
        };
        if (behaviour is null)
            return Task.FromResult(new CardTokenResult(false, Error: "The bank declined this card."));

        return Task.FromResult(new CardTokenResult(true,
            Token: $"fake_tok_{behaviour}_{Guid.NewGuid():N}",
            Brand: BrandOf(number),
            Last4: number[^4..]));
    }

    public Task<PaymentResult> HoldAsync(string cardToken, long amountTyiyn, string idempotencyKey, CancellationToken ct = default) =>
        Once(idempotencyKey, () => BehaviourOf(cardToken) == NoFunds
            ? Fail("Not enough money on the card.")
            : new PaymentResult(true, $"fake_hold_{BehaviourOf(cardToken)}_{amountTyiyn}_{Guid.NewGuid():N}"));

    public Task<PaymentResult> CaptureAsync(string holdReference, long amountTyiyn, string idempotencyKey, CancellationToken ct = default) =>
        Once(idempotencyKey, () =>
        {
            if (!holdReference.StartsWith("fake_hold_")) return Fail("Unknown hold.");
            if (amountTyiyn > AmountOf(holdReference)) return Fail("Can't take more than was held.");
            return BehaviourOf(holdReference) == FailCapture
                ? Fail("The bank refused the payment.")
                : new PaymentResult(true, $"fake_pay_ok_{amountTyiyn}_{Guid.NewGuid():N}");
        });

    public Task<PaymentResult> ReleaseAsync(string holdReference, CancellationToken ct = default) =>
        Task.FromResult(holdReference.StartsWith("fake_hold_")
            ? new PaymentResult(true, holdReference)
            : Fail("Unknown hold."));

    public Task<PaymentResult> ChargeAsync(string cardToken, long amountTyiyn, string idempotencyKey, CancellationToken ct = default) =>
        Once(idempotencyKey, () => BehaviourOf(cardToken) switch
        {
            NoFunds => Fail("Not enough money on the card."),
            FailCapture => Fail("The bank refused the payment."),
            _ => new PaymentResult(true, $"fake_pay_ok_{amountTyiyn}_{Guid.NewGuid():N}")
        });

    public Task<PaymentResult> RefundAsync(string paymentReference, long amountTyiyn, string idempotencyKey, CancellationToken ct = default) =>
        Once(idempotencyKey, () =>
        {
            if (!paymentReference.StartsWith("fake_pay_")) return Fail("Unknown payment.");
            return amountTyiyn > AmountOf(paymentReference)
                ? Fail("Can't refund more than was paid.")
                : new PaymentResult(true, $"fake_refund_{Guid.NewGuid():N}");
        });

    /// <summary>A repeated call with the same key gets the first answer, like a real processor.</summary>
    private Task<PaymentResult> Once(string idempotencyKey, Func<PaymentResult> operation) =>
        Task.FromResult(_byIdempotencyKey.GetOrAdd(idempotencyKey, _ => operation()));

    private static PaymentResult Fail(string error) => new(false, Error: error);

    // fake_tok_{behaviour}_{id}, fake_hold_{behaviour}_{amount}_{id}, fake_pay_{behaviour}_{amount}_{id}
    private static string BehaviourOf(string reference) => reference.Split('_') is { Length: >= 3 } parts ? parts[2] : Ok;

    private static long AmountOf(string reference) =>
        reference.Split('_') is { Length: >= 5 } parts && long.TryParse(parts[3], out var amount) ? amount : 0;

    private static string BrandOf(string number) => number switch
    {
        _ when number.StartsWith("9417") => "Elcart",
        _ when number.StartsWith('4') => "Visa",
        _ when number.Length >= 2 && number[0] == '5' && number[1] is >= '1' and <= '5' => "Mastercard",
        _ when number.Length >= 4 && int.Parse(number[..4]) is >= 2221 and <= 2720 => "Mastercard",
        _ => "Card"
    };

    private static bool PassesLuhn(string number)
    {
        if (number.Length is < 12 or > 19) return false;
        var sum = 0;
        for (var i = 0; i < number.Length; i++)
        {
            var digit = number[number.Length - 1 - i] - '0';
            if (i % 2 == 1)
            {
                digit *= 2;
                if (digit > 9) digit -= 9;
            }
            sum += digit;
        }
        return sum % 10 == 0;
    }
}
