using Carsharing.Application.Features.Admin.Rentals;
using Carsharing.Application.Features.Live;
using Carsharing.Application.Features.Rentals;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Tests;

/// <summary>Live (SignalR) events and push notifications produced by the rental flow.</summary>
public partial class RentalFlowTests
{
    [Fact]
    public async Task Booking_tells_the_customer_operators_and_the_map()
    {
        var rental = await Reserve();

        var mine = Assert.Single(_live.ToUser<RentalChanged>(_customer, LiveEvents.RentalChanged));
        Assert.Equal((rental.Id, RentalStatus.Reserved, PaymentStatus.Held), (mine.RentalId, mine.Status, mine.PaymentStatus));
        Assert.Single(_live.ToOperators<RentalChanged>(LiveEvents.RentalChanged));

        // Everyone learns the car left the map, but not where it is.
        var status = Assert.Single(_live.ToEveryone<CarStatusChanged>(LiveEvents.CarStatusChanged));
        Assert.Equal((_carId, CarStatus.Reserved), (status.CarId, status.Status));

        // Operators get the full car; the customer gets their car's position.
        Assert.Equal(CarStatus.Reserved, _live.ToOperators<List<CarLive>>(LiveEvents.CarsChanged).Single().Single().Status);
        var moved = Assert.Single(_live.ToUser<RentalCarMoved>(_customer, LiveEvents.RentalCarMoved));
        Assert.Equal((rental.Id, CarLat), (moved.RentalId, moved.Latitude));
    }

    [Fact]
    public async Task Telemetry_of_a_rented_car_goes_only_to_its_driver_and_operators()
    {
        var rental = await StartTrip();
        var stranger = Guid.NewGuid();
        _live.Clear();

        // What the telemetry sync does every few seconds.
        _clock.Advance(TimeSpan.FromMinutes(1));
        await using (var db = NewDb())
        {
            await Ops(db).RefreshAsync(await db.Cars.SingleAsync(c => c.Id == _carId), default);
            await db.SaveChangesAsync();
        }

        var moved = Assert.Single(_live.ToUser<RentalCarMoved>(_customer, LiveEvents.RentalCarMoved));
        Assert.Equal(rental.Id, moved.RentalId);
        Assert.NotEqual(CarLat, moved.Latitude); // it drove
        Assert.Single(_live.ToOperators<List<CarLive>>(LiveEvents.CarsChanged));
        Assert.Empty(_live.ToEveryone<CarStatusChanged>(LiveEvents.CarStatusChanged)); // status didn't change
        Assert.Empty(_live.Sent.Where(e => e.UserId == stranger));
        Assert.Empty(_live.Sent.Where(e => e.Audience == "everyone" && e.Message is RentalCarMoved or List<CarLive>));
    }

    [Fact]
    public async Task A_lost_booking_race_announces_nothing_about_the_loser()
    {
        var rival = Guid.NewGuid();
        await using (var db = NewDb())
        {
            db.Users.Add(Approved(rival, "+996555000002"));
            db.PaymentCards.Add(Card(rival));
            await db.SaveChangesAsync();
        }
        _live.Clear();

        // Both read the car as available before either saves.
        await using var db1 = NewDb();
        await using var db2 = NewDb();
        var first = new ReserveCarHandler(db1, new FixedUser(_customer), Ops(db1), Billing(db1), Settings);
        var second = new ReserveCarHandler(db2, new FixedUser(rival), Ops(db2), Billing(db2), Settings);
        await db1.Cars.SingleAsync(c => c.Id == _carId);
        await db2.Cars.SingleAsync(c => c.Id == _carId);
        await first.Handle(new ReserveCarCommand(_carId), default);
        await Assert.ThrowsAnyAsync<Exception>(() => second.Handle(new ReserveCarCommand(_carId), default));

        Assert.Single(_live.ToOperators<RentalChanged>(LiveEvents.RentalChanged));
        Assert.Empty(_live.Sent.Where(e => e.UserId == rival));
        Assert.Single(_live.ToEveryone<CarStatusChanged>(LiveEvents.CarStatusChanged));
    }

    [Fact]
    public async Task Customer_is_reminded_once_before_the_free_reservation_ends()
    {
        await Reserve(); // 15 free minutes

        async Task<int> Remind()
        {
            await using var db = NewDb();
            return await new RemindExpiringReservationsHandler(db, Ops(db), _push, Settings).Handle(new(), default);
        }

        _clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(0, await Remind()); // 4 minutes left: too early
        _clock.Advance(TimeSpan.FromMinutes(1.5));
        Assert.Equal(1, await Remind());
        Assert.Equal(0, await Remind()); // only once

        var reminder = Assert.Single(_push.To(_customer));
        Assert.Equal("3 min left to reach the car", reminder.Title);
        Assert.Contains("01KG100AAA", reminder.Body);
        Assert.Equal("reservation_ending", reminder.Data!["kind"]);
    }

    [Fact]
    public async Task Expiry_tells_the_customer_on_their_phone()
    {
        var rental = await Reserve();
        _clock.Advance(TimeSpan.FromMinutes(15));
        _live.Clear();
        await using (var db = NewDb())
            Assert.Equal(1, await new ExpireReservationsHandler(db, Ops(db), Billing(db), _push).Handle(new(), default));

        var push = Assert.Single(_push.To(_customer));
        Assert.Equal("Reservation expired", push.Title);
        Assert.Equal(rental.Id.ToString(), push.Data!["rentalId"]);

        // The app hears about the cancellation, then about the released deposit.
        var changes = _live.ToUser<RentalChanged>(_customer, LiveEvents.RentalChanged).ToList();
        Assert.Equal([PaymentStatus.Pending, PaymentStatus.NothingDue], changes.Select(c => c.PaymentStatus));
        Assert.All(changes, c => Assert.Equal(RentalStatus.Cancelled, c.Status));
        Assert.Equal(CarStatus.Available, _live.ToEveryone<CarStatusChanged>(LiveEvents.CarStatusChanged).Single().Status);
    }

    [Fact]
    public async Task Refused_payment_and_operator_ending_are_pushed()
    {
        await UseOnlyCard("failcapture");
        var rental = await StartTrip();
        _clock.Advance(TimeSpan.FromMinutes(3));

        await using (var db = NewDb())
            await new EndRentalByOperatorHandler(db, _gateway, Ops(db), Billing(db), _push)
                .Handle(new EndRentalByOperatorCommand(rental.Id), default);

        var titles = _push.To(_customer).Select(p => p.Title).ToList();
        Assert.Equal(["An operator ended your rental", "Payment failed"], titles);
        Assert.Contains("36 som", _push.To(_customer)[1].Body); // 3 min × 12 som
    }
}
