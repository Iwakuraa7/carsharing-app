using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Admin.Customers;
using Carsharing.Application.Features.Admin.Rentals;
using Carsharing.Application.Features.Live;
using Carsharing.Application.Features.Rentals;
using Carsharing.Domain.Common;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Tests;

/// <summary>Operator tools on top of the rental flow: the rental timeline and blocking customers.</summary>
public partial class RentalFlowTests
{
    private async Task<AdminRentalDetailDto> Detail(Guid rentalId)
    {
        await using var db = NewDb();
        return await new GetRentalDetailHandler(db, _clock).Handle(new GetRentalDetailQuery(rentalId), default);
    }

    [Fact]
    public async Task Every_step_of_a_trip_is_on_the_timeline()
    {
        var rental = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(5));
        await Run(new ParkCommand(rental.Id));
        _clock.Advance(TimeSpan.FromMinutes(2));
        await Run(new DriveCommand(rental.Id));
        _clock.Advance(TimeSpan.FromMinutes(1));
        await FinishTrip(rental.Id);

        var detail = await Detail(rental.Id);
        Assert.Equal(
            [RentalEventType.Reserved, RentalEventType.InspectionStarted, RentalEventType.DrivingStarted,
             RentalEventType.Parked, RentalEventType.DrivingResumed, RentalEventType.Completed],
            detail.Events.Select(e => e.Type));
        Assert.All(detail.Events, e => Assert.Equal(RentalActor.Customer, e.Actor));

        // Where and at what mileage the car was handed over and returned.
        var start = detail.Events[1];
        var end = detail.Events[^1];
        Assert.Equal(CarLat, start.Latitude!.Value, 4);
        Assert.Equal(10_000, start.OdometerKm);
        Assert.Equal(detail.EndLatitude, end.Latitude); // the same spot as the rental itself records
        Assert.True(end.OdometerKm >= start.OdometerKm);
        Assert.Equal(TimeSpan.FromMinutes(8), end.At - detail.Events[2].At);

        // The money for this rental, in order.
        Assert.Equal([PaymentKind.Hold, PaymentKind.Capture], detail.Payments.Select(p => p.Kind));
        Assert.Equal(detail.Rental.PriceTyiyn, detail.Payments[1].AmountTyiyn);
        Assert.Equal(5 * 60 + 60, detail.DrivingSeconds);
        Assert.Equal(2 * 60, detail.ParkingSeconds);
    }

    [Fact]
    public async Task Timeline_says_who_ended_the_rental()
    {
        var byOperator = await StartTrip();
        await using (var db = NewDb())
            await new EndRentalByOperatorHandler(db, _gateway, Ops(db), Billing(db), _push)
                .Handle(new EndRentalByOperatorCommand(byOperator.Id), default);
        var ended = (await Detail(byOperator.Id)).Events[^1];
        Assert.Equal((RentalEventType.Completed, RentalActor.Operator), (ended.Type, ended.Actor));

        var expired = await Reserve();
        _clock.Advance(TimeSpan.FromMinutes(15));
        await using (var db = NewDb())
            await new ExpireReservationsHandler(db, Ops(db), Billing(db), _push).Handle(new(), default);
        var cancelled = (await Detail(expired.Id)).Events[^1];
        Assert.Equal((RentalEventType.Cancelled, RentalActor.System), (cancelled.Type, cancelled.Actor));
    }

    [Fact]
    public async Task Rentals_from_before_the_event_log_get_a_timeline_from_their_timestamps()
    {
        var rental = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(3));
        await FinishTrip(rental.Id);
        await using (var db = NewDb())
        {
            db.RentalEvents.RemoveRange(db.RentalEvents.Where(e => e.RentalId == rental.Id));
            await db.SaveChangesAsync();
        }

        var events = (await Detail(rental.Id)).Events;
        Assert.Equal([RentalEventType.Reserved, RentalEventType.InspectionStarted, RentalEventType.DrivingStarted,
            RentalEventType.Completed], events.Select(e => e.Type));
    }

    [Fact]
    public async Task A_blocked_customer_cannot_book_until_unblocked()
    {
        async Task<CustomerDetailsDto> Block()
        {
            await using var db = NewDb();
            return await new BlockCustomerHandler(db, _clock, _push)
                .Handle(new BlockCustomerCommand(_customer, "  Left the car outside the zone.  "), default);
        }

        var blocked = await Block();
        Assert.True(blocked.IsBlocked);
        Assert.Equal("Left the car outside the zone.", blocked.BlockReason);

        var refused = await Assert.ThrowsAsync<ForbiddenException>(() => Reserve());
        Assert.Contains("Left the car outside the zone.", refused.Message);
        Assert.Equal("Your account is blocked", _push.To(_customer).Single().Title);

        // The app hears about it at once (and reloads the user, who now sees why).
        var live = _live.ToUser<AccountChanged>(_customer, LiveEvents.AccountChanged).Single();
        Assert.True(live.IsBlocked);

        await using (var db = NewDb())
        {
            var unblocked = await new UnblockCustomerHandler(db, _clock, _push).Handle(new UnblockCustomerCommand(_customer), default);
            Assert.False(unblocked.IsBlocked);
            Assert.Null(unblocked.BlockReason);
        }
        Assert.Equal(RentalStatus.Reserved, (await Reserve()).Status);

        await using (var db = NewDb())
            await Assert.ThrowsAsync<ConflictException>(() =>
                new UnblockCustomerHandler(db, _clock, _push).Handle(new UnblockCustomerCommand(_customer), default));
    }

    [Fact]
    public async Task Blocking_leaves_a_running_trip_alone_and_operators_cannot_be_blocked()
    {
        var rental = await StartTrip();
        await using (var db = NewDb())
            await new BlockCustomerHandler(db, _clock, _push).Handle(new BlockCustomerCommand(_customer, "Fraud check"), default);
        Assert.Equal(RentalStatus.Parked, (await Run(new ParkCommand(rental.Id))).Status);

        var admin = new User { Id = Guid.NewGuid(), PhoneNumber = "+996700000001", Role = UserRole.Admin };
        Assert.Throws<DomainException>(() => admin.Block("No", DateTime.UtcNow));
        Assert.Throws<DomainException>(() => new User().Block("   ", DateTime.UtcNow));
    }

    [Fact]
    public async Task Customer_page_adds_up_trips_money_and_cards()
    {
        var first = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(10));
        var done = await FinishTrip(first.Id);
        var cancelled = await Reserve();
        await Run(new CancelRentalCommand(cancelled.Id));

        await using var db = NewDb();
        var details = await new GetCustomerHandler(db, _clock).Handle(new GetCustomerQuery(_customer), default);

        Assert.Equal(1, details.Stats.Trips);
        Assert.Equal(1, details.Stats.CancelledBookings);
        Assert.Equal(done.PriceTyiyn, details.Stats.SpentTyiyn);
        Assert.Equal(0, details.Stats.DebtTyiyn);
        Assert.Equal(600, details.Stats.DrivingSeconds);
        Assert.Equal([cancelled.Id, first.Id], details.Rentals.Select(r => r.Id)); // newest first
        Assert.Equal("Visa •• 4242", Assert.Single(details.Cards).Label);
        Assert.False(details.IsBlocked);
    }
}
