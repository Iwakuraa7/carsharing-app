using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Payments;
using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Rentals;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Infrastructure.Payments;

namespace Carsharing.Tests;

/// <summary>Deposits, final charges, debts and refunds, on top of the rental flow fixture.</summary>
public partial class RentalFlowTests
{
    private const long Deposit = 300_00; // the default 300 som

    private async Task<RentalDto> FinishTrip(Guid rentalId)
    {
        _gateway.MoveTo("SIM-1", 42.8573, 74.6091); // Vefa Center
        return await Run(new FinishRentalCommand(rentalId));
    }

    private async Task<List<Payment>> Ledger()
    {
        await using var db = NewDb();
        return db.Payments.OrderBy(p => p.CreatedAt).ThenBy(p => p.Kind).ToList();
    }

    private async Task UseOnlyCard(string behaviour)
    {
        await using var db = NewDb();
        db.PaymentCards.RemoveRange(db.PaymentCards);
        db.PaymentCards.Add(Card(_customer, behaviour, "0341"));
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Booking_holds_a_deposit_and_the_trip_is_paid_from_it()
    {
        var rental = await Reserve();
        Assert.Equal(PaymentStatus.Held, rental.Payment.Status);
        Assert.Equal(Deposit, rental.Payment.DepositTyiyn);
        Assert.Equal("Visa •• 4242", rental.Payment.CardLabel);

        await Run(new StartInspectionCommand(rental.Id, null, null));
        await Run(new DriveCommand(rental.Id));
        _clock.Advance(TimeSpan.FromMinutes(5));
        var done = await FinishTrip(rental.Id);

        Assert.Equal(PaymentStatus.Paid, done.Payment.Status);
        Assert.Equal(done.PriceTyiyn, done.Payment.PaidTyiyn);
        Assert.Equal(0, done.Payment.AmountDueTyiyn);

        var ledger = await Ledger();
        Assert.Equal([PaymentKind.Hold, PaymentKind.Capture], ledger.Select(p => p.Kind));
        Assert.All(ledger, p => Assert.True(p.Succeeded));
        Assert.Equal(done.PriceTyiyn, ledger[1].AmountTyiyn);
    }

    [Fact]
    public async Task A_trip_dearer_than_the_deposit_is_charged_the_difference()
    {
        _settings.DepositSom = 1;
        var rental = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(2)); // 24 som
        var done = await FinishTrip(rental.Id);

        Assert.Equal(PaymentStatus.Paid, done.Payment.Status);
        var ledger = await Ledger();
        Assert.Equal(100, ledger.Single(p => p.Kind == PaymentKind.Capture).AmountTyiyn);
        Assert.Equal(done.PriceTyiyn - 100, ledger.Single(p => p.Kind == PaymentKind.Charge).AmountTyiyn);
    }

    [Fact]
    public async Task Booking_without_a_card_is_refused_and_changes_nothing()
    {
        await using (var db = NewDb())
        {
            db.PaymentCards.RemoveRange(db.PaymentCards);
            await db.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<PaymentRequiredException>(() => Reserve());
        Assert.Equal("no_card", error.Code);
        Assert.Equal(CarStatus.Available, (await LoadCar()).Status);
        await using var check = NewDb();
        Assert.Empty(check.Rentals);
    }

    [Fact]
    public async Task A_declined_deposit_is_logged_and_the_car_stays_free()
    {
        await UseOnlyCard("nofunds");

        var error = await Assert.ThrowsAsync<PaymentRequiredException>(() => Reserve());
        Assert.Equal("card_declined", error.Code);
        Assert.Contains("Not enough money", error.Message);
        Assert.Equal(CarStatus.Available, (await LoadCar()).Status);

        var hold = Assert.Single(await Ledger());
        Assert.False(hold.Succeeded);
        Assert.Null(hold.RentalId);
    }

    [Fact]
    public async Task A_refused_charge_becomes_a_debt_that_blocks_booking_until_paid()
    {
        await UseOnlyCard("failcapture");
        var rental = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(3));
        var done = await FinishTrip(rental.Id);

        Assert.Equal(RentalStatus.Completed, done.Status); // the trip ends anyway
        Assert.Equal(PaymentStatus.Unpaid, done.Payment.Status);
        Assert.Equal(done.PriceTyiyn, done.Payment.AmountDueTyiyn);
        Assert.Contains(await Ledger(), p => p.Kind == PaymentKind.Release && p.Succeeded); // deposit not left blocked

        var blocked = await Assert.ThrowsAsync<PaymentRequiredException>(() => Reserve());
        Assert.Equal("unpaid_trip", blocked.Code);

        // The same card still fails; a new card pays the debt.
        await using (var db = NewDb())
        {
            var debt = await Assert.ThrowsAsync<PaymentRequiredException>(() =>
                new PayRentalHandler(db, new FixedUser(_customer), Billing(db), _clock)
                    .Handle(new PayRentalCommand(rental.Id, null), default));
            Assert.Equal("card_declined", debt.Code);
        }
        var good = Card(_customer, "ok", "1111");
        await using (var db = NewDb())
        {
            db.PaymentCards.Add(good);
            await db.SaveChangesAsync();
        }
        await using (var db = NewDb())
        {
            var paid = await new PayRentalHandler(db, new FixedUser(_customer), Billing(db), _clock)
                .Handle(new PayRentalCommand(rental.Id, good.Id), default);
            Assert.Equal(PaymentStatus.Paid, paid.Payment.Status);
            Assert.Equal(0, paid.Payment.AmountDueTyiyn);
        }

        Assert.Equal(RentalStatus.Reserved, (await Reserve()).Status);
    }

    [Fact]
    public async Task Free_endings_release_the_deposit()
    {
        var expiring = await Reserve();
        _clock.Advance(TimeSpan.FromMinutes(15));
        await using (var db = NewDb())
            await new ExpireReservationsHandler(db, Ops(db), Billing(db), _push).Handle(new(), default);

        var cancelled = await Reserve();
        await Run(new StartInspectionCommand(cancelled.Id, null, null));
        _clock.Advance(TimeSpan.FromMinutes(5)); // within the free inspection
        await Run(new CancelRentalCommand(cancelled.Id));

        await using var check = NewDb();
        Assert.All(check.Rentals, r => Assert.Equal(PaymentStatus.NothingDue, r.PaymentStatus));
        var ledger = await Ledger();
        Assert.Equal(2, ledger.Count(p => p.Kind == PaymentKind.Release && p.Succeeded));
        Assert.DoesNotContain(ledger, p => p.Kind is PaymentKind.Capture or PaymentKind.Charge);
        Assert.Contains(ledger, p => p.RentalId == expiring.Id && p.Kind == PaymentKind.Release);
    }

    [Fact]
    public async Task Payment_that_failed_mid_way_is_finished_by_the_background_job()
    {
        var flaky = new FlakyProvider(new FakePaymentProvider());
        Payments = flaky;
        var rental = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(1));

        flaky.FailNextCapture = true;
        var done = await FinishTrip(rental.Id);
        Assert.Equal(RentalStatus.Completed, done.Status);
        Assert.Equal(PaymentStatus.Pending, done.Payment.Status);

        await using (var db = NewDb()) // too soon: the request itself may still be settling
            Assert.Equal(0, await new SettlePendingPaymentsHandler(db, Billing(db), _clock).Handle(new(), default));

        _clock.Advance(SettlePendingPaymentsHandler.Grace);
        await using (var db = NewDb())
            Assert.Equal(1, await new SettlePendingPaymentsHandler(db, Billing(db), _clock).Handle(new(), default));

        await using var check = NewDb();
        var settled = check.Rentals.Single();
        Assert.Equal(PaymentStatus.Paid, settled.PaymentStatus);
        Assert.Equal(settled.TotalPriceTyiyn, settled.PaidTyiyn);
    }

    [Fact]
    public async Task When_two_customers_race_for_a_car_the_losers_deposit_is_released()
    {
        var second = Guid.NewGuid();
        await using (var setup = NewDb())
        {
            setup.Users.Add(Approved(second, "+996555000003"));
            setup.PaymentCards.Add(Card(second));
            setup.SaveChanges();
        }
        await using var secondDb = NewDb();
        _ = secondDb.Cars.Single(c => c.Id == _carId);
        await Reserve();

        await Assert.ThrowsAsync<ConflictException>(() =>
            new ReserveCarHandler(secondDb, new FixedUser(second), Ops(secondDb), Billing(secondDb), Settings)
                .Handle(new ReserveCarCommand(_carId), default));

        // In Postgres the loser's ledger is exactly Hold + Release, both without a rental (the failed save is
        // rolled back; checked end to end). The in-memory provider keeps the half-saved rows, so check what matters:
        // the deposit is released, and the logged hold says why.
        var losers = (await Ledger()).Where(p => p.UserId == second).ToList();
        Assert.Contains(losers, p => p is { Kind: PaymentKind.Release, Succeeded: true, RentalId: null });
        Assert.Contains(losers, p => p is { Kind: PaymentKind.Hold, RentalId: null, Note: "Booking failed; deposit released" });
    }

    [Fact]
    public async Task Operator_can_refund_part_of_a_trip_but_not_more_than_was_paid()
    {
        var rental = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(10)); // 120 som
        var done = await FinishTrip(rental.Id);
        var operatorId = Guid.NewGuid();

        await using (var db = NewDb())
        {
            var refunded = await new RefundRentalHandler(db, new FixedUser(operatorId), Billing(db), _clock)
                .Handle(new RefundRentalCommand(rental.Id, 50_00, "Dirty car"), default);
            Assert.Equal(50_00, refunded.Payment.RefundedTyiyn);
        }
        await using (var db = NewDb())
        {
            await Assert.ThrowsAsync<ConflictException>(() =>
                new RefundRentalHandler(db, new FixedUser(operatorId), Billing(db), _clock)
                    .Handle(new RefundRentalCommand(rental.Id, done.PriceTyiyn, "Too much"), default));
        }

        var refund = (await Ledger()).Single(p => p.Kind == PaymentKind.Refund);
        Assert.Equal(operatorId, refund.OperatorId);
        Assert.Equal("Dirty car", refund.Note);
        Assert.NotNull(refund.RefundOfId);
    }

    // ---- Cards ----

    private async Task<PaymentCardDto> AddCard(string number, int year = 2030)
    {
        await using var db = NewDb();
        return await new AddCardHandler(db, new FixedUser(_customer), new FakePaymentProvider(), _clock)
            .Handle(new AddCardCommand(number, 12, year, "123"), default);
    }

    [Fact]
    public async Task Cards_are_tokenised_and_only_safe_details_are_kept()
    {
        var card = await AddCard("5555 5555 5555 4444");
        Assert.Equal("Mastercard", card.Brand);
        Assert.Equal("4444", card.Last4);
        Assert.False(card.IsDefault); // the fixture's card came first

        await using var db = NewDb();
        var stored = db.PaymentCards.Single(c => c.Id == card.Id);
        Assert.StartsWith("fake_tok_", stored.ProviderToken);
        Assert.DoesNotContain("5555555555554444", stored.ProviderToken);

        Assert.Equal("Elcart", (await AddCard("9417 0000 0000 0008")).Brand);
    }

    [Fact]
    public async Task Bad_declined_duplicate_and_expired_cards_are_refused()
    {
        Assert.Equal("card_declined", (await Assert.ThrowsAsync<PaymentRequiredException>(() => AddCard("4242 4242 4242 4241"))).Code);
        Assert.Equal("card_declined", (await Assert.ThrowsAsync<PaymentRequiredException>(() => AddCard("4000 0000 0000 0002"))).Code);
        await Assert.ThrowsAsync<ConflictException>(() => AddCard("4000 0000 0000 0077", 2025));

        await AddCard("4000 0000 0000 0077");
        await Assert.ThrowsAsync<ConflictException>(() => AddCard("4000 0000 0000 0077"));
    }

    [Fact]
    public async Task The_card_paying_for_a_trip_cannot_be_removed_and_removing_the_default_picks_another()
    {
        var spare = await AddCard("5555 5555 5555 4444");
        Guid fixtureCard;
        await using (var db = NewDb()) fixtureCard = db.PaymentCards.Single(c => c.IsDefault).Id;

        var rental = await Reserve();
        await using (var db = NewDb())
            await Assert.ThrowsAsync<ConflictException>(() =>
                new RemoveCardHandler(db, new FixedUser(_customer), _clock).Handle(new(fixtureCard), default));

        await Run(new CancelRentalCommand(rental.Id));
        await using (var db = NewDb())
            await new RemoveCardHandler(db, new FixedUser(_customer), _clock).Handle(new(fixtureCard), default);

        await using var check = NewDb();
        Assert.True(check.PaymentCards.Single(c => c.Id == spare.Id).IsDefault);
        Assert.NotNull(check.PaymentCards.Single(c => c.Id == fixtureCard).RemovedAt); // kept for the ledger
    }

    [Fact]
    public async Task Fake_bank_answers_a_repeated_request_the_same_way()
    {
        var bank = new FakePaymentProvider();
        var first = await bank.ChargeAsync("fake_tok_ok_1", 500, "key-1");
        var again = await bank.ChargeAsync("fake_tok_ok_1", 500, "key-1");
        var other = await bank.ChargeAsync("fake_tok_ok_1", 500, "key-2");

        Assert.Equal(first.Reference, again.Reference);
        Assert.NotEqual(first.Reference, other.Reference);
        Assert.False((await bank.CaptureAsync("fake_hold_ok_100_x", 101, "key-3")).Success); // more than held
    }

    /// <summary>A bank that times out once, to leave a rental half-settled.</summary>
    private class FlakyProvider(IPaymentProvider inner) : IPaymentProvider
    {
        public bool FailNextCapture { get; set; }

        public Task<PaymentResult> CaptureAsync(string holdReference, long amountTyiyn, string idempotencyKey, CancellationToken ct = default)
        {
            if (!FailNextCapture) return inner.CaptureAsync(holdReference, amountTyiyn, idempotencyKey, ct);
            FailNextCapture = false;
            throw new HttpRequestException("Bank timeout");
        }

        public Task<CardTokenResult> AddCardAsync(CardDetails card, CancellationToken ct = default) => inner.AddCardAsync(card, ct);
        public Task<PaymentResult> HoldAsync(string cardToken, long amountTyiyn, string idempotencyKey, CancellationToken ct = default) =>
            inner.HoldAsync(cardToken, amountTyiyn, idempotencyKey, ct);
        public Task<PaymentResult> ReleaseAsync(string holdReference, CancellationToken ct = default) => inner.ReleaseAsync(holdReference, ct);
        public Task<PaymentResult> ChargeAsync(string cardToken, long amountTyiyn, string idempotencyKey, CancellationToken ct = default) =>
            inner.ChargeAsync(cardToken, amountTyiyn, idempotencyKey, ct);
        public Task<PaymentResult> RefundAsync(string paymentReference, long amountTyiyn, string idempotencyKey, CancellationToken ct = default) =>
            inner.RefundAsync(paymentReference, amountTyiyn, idempotencyKey, ct);
    }
}
