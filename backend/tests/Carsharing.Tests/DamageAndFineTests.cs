using System.Text;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Damage;
using Carsharing.Application.Features.Admin.Fines;
using Carsharing.Application.Features.Admin.Reports;
using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Damage;
using Carsharing.Application.Features.Fines;
using Carsharing.Application.Features.Live;
using Carsharing.Application.Features.Rentals;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Tests;

/// <summary>Step 7: damage reports, fines and the trip receipt.</summary>
public partial class RentalFlowTests
{
    private readonly MemoryStorage _storage = new();
    private readonly Guid _operator = Guid.NewGuid();

    private static UploadedPhoto Photo(string text = "jpeg bytes") =>
        new(new MemoryStream(Encoding.UTF8.GetBytes(text)), text.Length, "image/jpeg");

    private async Task<DamageReportDto> ReportDamage(Guid rentalId, Guid? userId = null, int photos = 2,
        DamageArea area = DamageArea.Front, string description = "Scratch on the front bumper")
    {
        await using var db = NewDb();
        return await new ReportDamageHandler(db, new FixedUser(userId ?? _customer), _storage, _clock)
            .Handle(new ReportDamageCommand(rentalId, area, description,
                Enumerable.Range(0, photos).Select(i => Photo($"photo {i}")).ToList()), default);
    }

    private async Task<AdminFineDto> IssueFine(Guid userId, long amount = 50_000, Guid? rentalId = null, Guid? damageReportId = null,
        FineType type = FineType.TrafficTicket)
    {
        await using var db = NewDb();
        return await new IssueFineHandler(db, new FixedUser(_operator), Billing(db), _clock, _push)
            .Handle(new IssueFineCommand(userId, type, amount, "Speed camera on Chui Avenue, 82 km/h.", rentalId, damageReportId), default);
    }

    private async Task<Guid> AddCustomer(string phone, string cardBehaviour = "ok")
    {
        var id = Guid.NewGuid();
        await using var db = NewDb();
        db.Users.Add(Approved(id, phone));
        db.PaymentCards.Add(Card(id, cardBehaviour));
        await db.SaveChangesAsync();
        return id;
    }

    /// <summary>Another customer's full trip in the test car.</summary>
    private async Task<RentalDto> TripBy(Guid userId)
    {
        var rental = await Reserve(userId);
        await using (var db = NewDb())
        {
            var user = new FixedUser(userId);
            await new StartInspectionHandler(user, Ops(db), Settings).Handle(new StartInspectionCommand(rental.Id, null, null), default);
        }
        await using (var db = NewDb())
            await new DriveHandler(new FixedUser(userId), Ops(db)).Handle(new DriveCommand(rental.Id), default);
        _clock.Advance(TimeSpan.FromMinutes(12));
        _gateway.MoveTo("SIM-1", 42.8573, 74.6091);
        await using (var db = NewDb())
            return await new FinishRentalHandler(new FixedUser(userId), Ops(db), Billing(db)).Handle(new FinishRentalCommand(rental.Id), default);
    }

    // ---- Damage ----

    [Fact]
    public async Task Damage_found_at_inspection_is_stored_with_photos_and_shown_to_the_next_driver()
    {
        var rental = await Reserve();
        await Assert.ThrowsAsync<ConflictException>(() => ReportDamage(rental.Id)); // not at the car yet

        await Run(new StartInspectionCommand(rental.Id, null, null));
        var report = await ReportDamage(rental.Id, photos: 3);

        Assert.True(report.FoundAtInspection);
        Assert.Equal(DamageStatus.New, report.Status);
        Assert.Equal(3, report.PhotoIds.Count);
        Assert.Equal(3, _storage.Objects.Count);
        Assert.All(_storage.Objects.Keys, k => Assert.StartsWith($"damage/{report.Id}/", k));
        Assert.Single(_live.ToOperators<DamageChanged>(LiveEvents.DamageChanged));

        await using var db = NewDb();
        var known = await new GetCarDamageHandler(db, new FixedUser(_customer)).Handle(new GetCarDamageQuery(rental.Id), default);
        Assert.True(Assert.Single(known).ReportedByYou);
    }

    [Fact]
    public void Damage_reports_need_one_to_six_photos_and_a_description()
    {
        var validator = new ReportDamageValidator();
        var id = Guid.NewGuid();
        Assert.False(validator.Validate(new ReportDamageCommand(id, DamageArea.Front, "Dent", [])).IsValid);
        Assert.False(validator.Validate(new ReportDamageCommand(id, DamageArea.Front, "Dent",
            Enumerable.Range(0, 7).Select(_ => Photo()).ToList())).IsValid);
        Assert.False(validator.Validate(new ReportDamageCommand(id, DamageArea.Front, " ", [Photo()])).IsValid);
        Assert.False(validator.Validate(new ReportDamageCommand(id, DamageArea.Front, "Dent",
            [new UploadedPhoto(Stream.Null, 1, "application/pdf")])).IsValid);
        Assert.True(validator.Validate(new ReportDamageCommand(id, DamageArea.Interior, "Dirty seats", [Photo()])).IsValid);
    }

    [Fact]
    public async Task Operator_sees_who_had_the_car_before_and_can_fine_them()
    {
        var previousDriver = await AddCustomer("+996555000077");
        var earlier = await TripBy(previousDriver);
        _clock.Advance(TimeSpan.FromHours(1));

        var rental = await Reserve();
        await Run(new StartInspectionCommand(rental.Id, null, null));
        var report = await ReportDamage(rental.Id);

        AdminDamageDetailDto detail;
        await using (var db = NewDb())
            detail = await new GetDamageReportHandler(db, _clock).Handle(new GetDamageReportQuery(report.Id), default);
        Assert.Equal(earlier.Id, detail.LikelyResponsible!.Id);
        Assert.Equal(previousDriver, detail.LikelyResponsible.UserId);
        Assert.Equal(2, detail.PhotoIds.Count);

        await using (var db = NewDb())
            detail = await new ReviewDamageHandler(db, new FixedUser(_operator), _clock)
                .Handle(new ReviewDamageCommand(report.Id, DamageStatus.Confirmed, "Fresh scratch, not on the last photos."), default);
        Assert.Equal(DamageStatus.Confirmed, detail.Report.Status);

        var fine = await IssueFine(previousDriver, 300_000, earlier.Id, report.Id, FineType.Damage);
        Assert.Equal(FineStatus.Paid, fine.Status);
        await using (var db = NewDb())
            detail = await new GetDamageReportHandler(db, _clock).Handle(new GetDamageReportQuery(report.Id), default);
        Assert.Equal(fine.Id, Assert.Single(detail.Fines).Id);
    }

    [Fact]
    public async Task Damage_reported_during_a_trip_points_at_that_trip()
    {
        var rental = await StartTrip();
        var report = await ReportDamage(rental.Id, area: DamageArea.Rear, description: "Someone hit me while parked");
        Assert.False(report.FoundAtInspection);

        await using var db = NewDb();
        var detail = await new GetDamageReportHandler(db, _clock).Handle(new GetDamageReportQuery(report.Id), default);
        Assert.Equal(rental.Id, detail.LikelyResponsible!.Id);
    }

    [Fact]
    public async Task Damage_photos_are_only_for_the_reporter_operators_and_the_current_driver()
    {
        var rental = await StartTrip();
        var report = await ReportDamage(rental.Id, photos: 1);
        var photoId = report.PhotoIds[0];
        _gateway.MoveTo("SIM-1", 42.8573, 74.6091);
        await Run(new FinishRentalCommand(rental.Id));

        async Task<string> Get(Guid userId)
        {
            await using var db = NewDb();
            var file = await new GetDamagePhotoHandler(db, new FixedUser(userId), _storage)
                .Handle(new GetDamagePhotoQuery(report.Id, photoId), default);
            return await new StreamReader(file.Content).ReadToEndAsync();
        }

        Assert.Equal("photo 0", await Get(_customer));

        var admin = Guid.NewGuid();
        var stranger = await AddCustomer("+996555000088");
        await using (var db = NewDb())
        {
            db.Users.Add(new User { Id = admin, PhoneNumber = "+996700000001", Role = UserRole.Admin });
            await db.SaveChangesAsync();
        }
        Assert.Equal("photo 0", await Get(admin));
        await Assert.ThrowsAsync<NotFoundException>(() => Get(stranger));

        // Renting the same car now: they may look at its known damage.
        var next = await Reserve(stranger);
        Assert.Equal("photo 0", await Get(stranger));
        Assert.NotNull(next);
    }

    // ---- Fines ----

    [Fact]
    public async Task A_fine_is_charged_to_the_card_at_once_and_kept_apart_from_trip_money()
    {
        var trip = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(10));
        await FinishTrip(trip.Id);
        _live.Clear();

        var fine = await IssueFine(_customer, 50_000, trip.Id);
        Assert.Equal(FineStatus.Paid, fine.Status);
        Assert.Equal("01KG100AAA", fine.CarPlate);
        Assert.Equal("Fine: 500 som", _push.To(_customer).Last().Title);
        Assert.Single(_live.ToUser<FineChanged>(_customer, LiveEvents.FineChanged));

        var ledger = await Ledger();
        var charge = ledger.Single(p => p.FineId == fine.Id);
        Assert.Equal((PaymentKind.Charge, true, 50_000L, (Guid?)null), (charge.Kind, charge.Succeeded, charge.AmountTyiyn, charge.RentalId));

        // Refunding the trip never touches the fine's money.
        await using (var db = NewDb())
        {
            var rental = db.Rentals.Single(r => r.Id == trip.Id);
            await Billing(db).RefundAsync(rental, rental.RefundableTyiyn, "Goodwill", _operator, default);
        }
        Assert.DoesNotContain(await Ledger(), p => p.Kind == PaymentKind.Refund && p.FineId != null);

        // Reports count it once, on its own.
        await using (var db = NewDb())
        {
            var day = BishkekTime.Today(_clock);
            var report = await new GetReportHandler(db).Handle(new GetReportQuery(day, day), default);
            Assert.Equal(50_000, report.Totals.FinesTyiyn);
        }
    }

    [Fact]
    public async Task An_unpaid_fine_blocks_booking_until_the_customer_pays_it()
    {
        await using (var db = NewDb())
        {
            db.PaymentCards.Single(c => c.UserId == _customer).ProviderToken = $"fake_tok_nofunds_{Guid.NewGuid():N}";
            await db.SaveChangesAsync();
        }

        var fine = await IssueFine(_customer, 70_000);
        Assert.Equal(FineStatus.Unpaid, fine.Status);
        Assert.Equal("Fine to pay: 700 som", _push.To(_customer).Last().Title);

        var refused = await Assert.ThrowsAsync<PaymentRequiredException>(() => Reserve());
        Assert.Equal("unpaid_fine", refused.Code);

        BillingDto billing;
        await using (var db = NewDb())
            billing = await new GetBillingHandler(db, new FixedUser(_customer), _clock, Settings).Handle(new GetBillingQuery(), default);
        Assert.Equal(70_000, billing.AmountDueTyiyn);
        Assert.Equal(fine.Id, Assert.Single(billing.UnpaidFines).Id);

        // Paying with the same refused card fails; with a new card it works.
        await using (var db = NewDb())
            await Assert.ThrowsAsync<PaymentRequiredException>(() =>
                new PayFineHandler(db, new FixedUser(_customer), Billing(db)).Handle(new PayFineCommand(fine.Id, null), default));
        var good = Card(_customer, last4: "5555");
        await using (var db = NewDb())
        {
            db.PaymentCards.Add(good);
            await db.SaveChangesAsync();
        }
        await using (var db = NewDb())
        {
            var paid = await new PayFineHandler(db, new FixedUser(_customer), Billing(db)).Handle(new PayFineCommand(fine.Id, good.Id), default);
            Assert.Equal(FineStatus.Paid, paid.Status);
        }

        Assert.Equal(RentalStatus.Reserved, (await Reserve()).Status);
        // Refused when issued, refused again on the same card, then paid with the new one.
        Assert.Equal([false, false, true], (await Ledger()).Where(p => p.FineId == fine.Id).Select(p => p.Succeeded));
    }

    [Fact]
    public async Task Cancelling_a_paid_fine_refunds_it_and_an_unpaid_one_unblocks_booking()
    {
        var paid = await IssueFine(_customer, 40_000);
        await using (var db = NewDb())
            paid = await new CancelFineHandler(db, new FixedUser(_operator), Billing(db), _clock, _push)
                .Handle(new CancelFineCommand(paid.Id, "The ticket was for another car."), default);
        Assert.Equal((FineStatus.Cancelled, "The ticket was for another car."), (paid.Status, paid.CancelReason));
        var refund = (await Ledger()).Single(p => p.FineId == paid.Id && p.Kind == PaymentKind.Refund);
        Assert.Equal((true, 40_000L), (refund.Succeeded, refund.AmountTyiyn));
        Assert.Contains("money is on its way back", _push.To(_customer).Last().Body);

        await using (var db = NewDb())
        {
            db.PaymentCards.Single(c => c.UserId == _customer).ProviderToken = $"fake_tok_nofunds_{Guid.NewGuid():N}";
            await db.SaveChangesAsync();
        }
        var unpaid = await IssueFine(_customer, 10_000);
        await Assert.ThrowsAsync<PaymentRequiredException>(() => Reserve());
        await using (var db = NewDb())
            await new CancelFineHandler(db, new FixedUser(_operator), Billing(db), _clock, _push)
                .Handle(new CancelFineCommand(unpaid.Id, "Goodwill"), default);
        Assert.DoesNotContain(await Ledger(), p => p.FineId == unpaid.Id && p.Kind == PaymentKind.Refund);

        await using (var db = NewDb())
            await Assert.ThrowsAsync<ConflictException>(() =>
                new CancelFineHandler(db, new FixedUser(_operator), Billing(db), _clock, _push)
                    .Handle(new CancelFineCommand(unpaid.Id, "Again"), default));
    }

    [Fact]
    public async Task Fines_are_only_for_customers_and_their_own_trips()
    {
        var other = await AddCustomer("+996555000099");
        var othersTrip = await TripBy(other);

        await Assert.ThrowsAsync<NotFoundException>(() => IssueFine(_customer, rentalId: othersTrip.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => IssueFine(Guid.NewGuid()));

        var admin = Guid.NewGuid();
        await using (var db = NewDb())
        {
            db.Users.Add(new User { Id = admin, PhoneNumber = "+996700000002", Role = UserRole.Admin });
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<ConflictException>(() => IssueFine(admin));

        var validator = new IssueFineValidator();
        Assert.False(validator.Validate(new IssueFineCommand(other, FineType.Other, 0, "x")).IsValid);
        Assert.False(validator.Validate(new IssueFineCommand(other, FineType.Other, 100, "")).IsValid);
    }

    // ---- Trip history ----

    [Fact]
    public async Task The_receipt_has_the_steps_money_damage_and_fines_of_a_trip()
    {
        var rental = await Reserve();
        await Run(new StartInspectionCommand(rental.Id, null, null));
        await ReportDamage(rental.Id, photos: 1, area: DamageArea.Interior, description: "Crumbs on the seats");
        await Run(new DriveCommand(rental.Id));
        _clock.Advance(TimeSpan.FromMinutes(7));
        await Run(new ParkCommand(rental.Id));
        _clock.Advance(TimeSpan.FromMinutes(3));
        await FinishTrip(rental.Id);
        await IssueFine(_customer, 20_000, rental.Id, type: FineType.Parking);

        TripReceiptDto receipt;
        await using (var db = NewDb())
            receipt = await new GetTripReceiptHandler(db, new FixedUser(_customer), _clock).Handle(new GetTripReceiptQuery(rental.Id), default);

        Assert.Equal(RentalStatus.Completed, receipt.Rental.Status);
        Assert.Equal([RentalEventType.Reserved, RentalEventType.InspectionStarted, RentalEventType.DrivingStarted,
            RentalEventType.Parked, RentalEventType.Completed], receipt.Events.Select(e => e.Type));
        Assert.Equal([PaymentKind.Hold, PaymentKind.Capture], receipt.Payments.Select(p => p.Kind));
        Assert.All(receipt.Payments, p => Assert.Equal("Visa •• 4242", p.CardLabel));
        Assert.Equal("Crumbs on the seats", Assert.Single(receipt.Damage).Description);
        Assert.Equal(FineType.Parking, Assert.Single(receipt.Fines).Type); // the fine's charge isn't in the trip's payments

        var stranger = await AddCustomer("+996555000066");
        await using (var db = NewDb())
            await Assert.ThrowsAsync<NotFoundException>(() =>
                new GetTripReceiptHandler(db, new FixedUser(stranger), _clock).Handle(new GetTripReceiptQuery(rental.Id), default));
    }

    [Fact]
    public async Task Trip_history_comes_a_page_at_a_time_newest_first()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var r = await Reserve();
            ids.Add(r.Id);
            await Run(new CancelRentalCommand(r.Id));
            _clock.Advance(TimeSpan.FromMinutes(1));
        }

        async Task<List<RentalDto>> Page(int page)
        {
            await using var db = NewDb();
            return await new GetMyRentalsHandler(db, new FixedUser(_customer), _clock).Handle(new GetMyRentalsQuery(page, 2), default);
        }

        Assert.Equal([ids[2], ids[1]], (await Page(1)).Select(r => r.Id));
        Assert.Equal([ids[0]], (await Page(2)).Select(r => r.Id));
    }
}
