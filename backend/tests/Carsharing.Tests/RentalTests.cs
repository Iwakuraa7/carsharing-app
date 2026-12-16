using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Rentals;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Common;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Carsharing.Domain.Zones;
using Carsharing.Infrastructure.Fleet;
using Carsharing.Infrastructure.Payments;
using Carsharing.Infrastructure.Telematics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Carsharing.Tests;

/// <summary>The rental state machine on its own: phases, metering and prices.</summary>
public class RentalDomainTests
{
    private static readonly DateTime T0 = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    // Economy: 12 som/min driving, 3 som/min parking, 15 min free reservation, 7 min free inspection.
    private static readonly Tariff Economy = new(1200, 300, 15, 7);

    private static Car NewCar() => new()
    {
        Id = Guid.NewGuid(),
        PlateNumber = "01KG100AAA",
        TelematicsId = "SIM-T",
        Status = CarStatus.Available,
        OdometerKm = 10_000,
        Location = Car.GeoPoint(42.87, 74.60)
    };

    [Fact]
    public void Full_trip_bills_driving_and_parking_minutes_and_frees_the_car()
    {
        var car = NewCar();
        var rental = Rental.Reserve(Guid.NewGuid(), car, Economy, T0);
        Assert.Equal(CarStatus.Reserved, car.Status);
        Assert.Equal(T0.AddMinutes(15), rental.ReservationExpiresAt);

        rental.StartInspection(car, T0.AddMinutes(5));      // reservation itself is free
        Assert.Equal(CarStatus.InRental, car.Status);
        rental.Drive(T0.AddMinutes(9));                       // 4 min inspection: within the free 7
        rental.Park(T0.AddMinutes(29));                       // 20 min driving
        Assert.Equal(20 * 1200, rental.PriceAt(T0.AddMinutes(29)));
        rental.Drive(T0.AddMinutes(39));                      // 10 min parked
        car.OdometerKm += 14;
        rental.Complete(car, T0.AddMinutes(49));              // 10 more min driving

        Assert.Equal(RentalStatus.Completed, rental.Status);
        Assert.Equal(CarStatus.Available, car.Status);
        Assert.Equal(30 * 60, rental.DrivingSeconds);
        Assert.Equal(10 * 60, rental.ParkingSeconds);
        Assert.Equal(4 * 60, rental.InspectionSeconds);
        Assert.Equal(30 * 1200 + 10 * 300, rental.TotalPriceTyiyn); // 390 som
        Assert.Equal(rental.TotalPriceTyiyn, rental.PriceAt(T0.AddHours(5))); // frozen once ended
        Assert.Equal(10_014, rental.EndOdometerKm);
        Assert.Equal(T0.AddMinutes(9), rental.DrivingStartedAt);
    }

    [Fact]
    public void Inspection_beyond_the_free_minutes_is_billed_at_the_parking_rate_even_when_cancelled()
    {
        var car = NewCar();
        var rental = Rental.Reserve(Guid.NewGuid(), car, Economy, T0);
        rental.StartInspection(car, T0.AddMinutes(1));

        Assert.Equal(0, rental.PriceAt(T0.AddMinutes(8)));          // exactly 7 free minutes
        rental.Cancel(car, CancellationReason.ByCustomer, T0.AddMinutes(11)); // 10 min inspection

        Assert.Equal(RentalStatus.Cancelled, rental.Status);
        Assert.Equal(CancellationReason.ByCustomer, rental.CancellationReason);
        Assert.Equal(3 * 300, rental.TotalPriceTyiyn);
        Assert.Equal(CarStatus.Available, car.Status);
    }

    [Fact]
    public void Billing_is_per_second()
    {
        var car = NewCar();
        var rental = Rental.Reserve(Guid.NewGuid(), car, Economy, T0);
        rental.StartInspection(car, T0);
        rental.Drive(T0);

        Assert.Equal(1800, rental.PriceAt(T0.AddSeconds(90))); // 1.5 min × 12 som
    }

    [Fact]
    public void Steps_must_happen_in_order()
    {
        var car = NewCar();
        var rental = Rental.Reserve(Guid.NewGuid(), car, Economy, T0);

        Assert.Throws<DomainException>(() => rental.Drive(T0));            // not inspected
        Assert.Throws<DomainException>(() => rental.Park(T0));
        Assert.Throws<DomainException>(() => rental.Complete(car, T0));

        rental.StartInspection(car, T0);
        Assert.Throws<DomainException>(() => rental.StartInspection(car, T0));
        Assert.Throws<DomainException>(() => rental.Park(T0));             // not driving

        rental.Drive(T0);
        Assert.Throws<DomainException>(() => rental.Cancel(car, CancellationReason.ByCustomer, T0));

        rental.Complete(car, T0.AddMinutes(1));
        Assert.Throws<DomainException>(() => rental.Drive(T0.AddMinutes(2)));
    }

    [Fact]
    public void Only_an_available_car_can_be_reserved()
    {
        var car = NewCar();
        car.Status = CarStatus.Service;
        Assert.Throws<DomainException>(() => Rental.Reserve(Guid.NewGuid(), car, Economy, T0));
    }

    [Fact]
    public void Expired_reservation_cannot_be_unlocked()
    {
        var car = NewCar();
        var rental = Rental.Reserve(Guid.NewGuid(), car, Economy, T0);

        Assert.False(rental.IsReservationExpired(T0.AddMinutes(14)));
        Assert.True(rental.IsReservationExpired(T0.AddMinutes(15)));
        Assert.Throws<DomainException>(() => rental.StartInspection(car, T0.AddMinutes(15)));
    }
}

/// <summary>The rental commands end to end: database (in memory), car simulator, zones, clock.</summary>
public partial class RentalFlowTests
{
    private IPaymentProvider Payments = new FakePaymentProvider();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly SimulatedCarGateway _gateway;
    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly RentalSettings _settings = new() { MaxUnlockDistanceMeters = 0 };
    private readonly Guid _customer = Guid.NewGuid();
    private readonly Guid _carId = Guid.NewGuid();

    // TSUM: inside the operating zone, away from no-parking zones.
    private const double CarLat = 42.8763, CarLng = 74.6122;

    public RentalFlowTests()
    {
        _gateway = new SimulatedCarGateway(_clock);
        using var db = NewDb();
        db.Users.Add(Approved(_customer, "+996555000001"));
        db.PaymentCards.Add(Card(_customer));
        db.Zones.AddRange(DemoFleet.Zones());
        db.Cars.Add(new Car
        {
            Id = _carId, PlateNumber = "01KG100AAA", Make = "Kia", Model = "Rio", Class = CarClass.Economy,
            TelematicsId = "SIM-1", FullRangeKm = 500, EnergyLevel = 80, OdometerKm = 10_000,
            Status = CarStatus.Available, Location = Car.GeoPoint(CarLat, CarLng)
        });
        db.SaveChanges();
        _gateway.Place("SIM-1", CarLat, CarLng, 80, 10_000);
        _live.Clear(); // only events from the test itself
    }

    private static User Approved(Guid id, string phone) => new()
    {
        Id = id, PhoneNumber = phone, VerificationStatus = VerificationStatus.Approved, CreatedAt = DateTime.UtcNow
    };

    /// <summary>A card on the fake bank; <paramref name="behaviour"/> is ok, nofunds or failcapture.</summary>
    internal static PaymentCard Card(Guid userId, string behaviour = "ok", string last4 = "4242") => new()
    {
        Id = Guid.NewGuid(), UserId = userId, ProviderToken = $"fake_tok_{behaviour}_{Guid.NewGuid():N}",
        Brand = "Visa", Last4 = last4, ExpMonth = 12, ExpYear = 2030, IsDefault = true, CreatedAt = DateTime.UtcNow
    };

    private readonly RecordingLiveUpdates _live = new();
    private readonly RecordingPush _push = new();

    private TestDbContext NewDb() => TestDbContext.Create(_dbName, _live);

    private BillingService Billing(TestDbContext db) =>
        new(db, Payments, _clock, Settings, _push, NullLogger<BillingService>.Instance);

    private RentalOperations Ops(TestDbContext db) => new(db, _gateway, _clock);

    private IOptions<RentalSettings> Settings => Options.Create(_settings);

    private async Task<RentalDto> Reserve(Guid? userId = null)
    {
        await using var db = NewDb();
        return await new ReserveCarHandler(db, new FixedUser(userId ?? _customer), Ops(db), Billing(db), Settings)
            .Handle(new ReserveCarCommand(_carId), default);
    }

    private async Task<RentalDto> Run<TCommand>(TCommand command)
    {
        await using var db = NewDb();
        var user = new FixedUser(_customer);
        var ops = Ops(db);
        return command switch
        {
            StartInspectionCommand c => await new StartInspectionHandler(user, ops, Settings).Handle(c, default),
            DriveCommand c => await new DriveHandler(user, ops).Handle(c, default),
            ParkCommand c => await new ParkHandler(user, ops).Handle(c, default),
            FinishRentalCommand c => await new FinishRentalHandler(user, ops, Billing(db)).Handle(c, default),
            CancelRentalCommand c => await new CancelRentalHandler(user, ops, Billing(db)).Handle(c, default),
            _ => throw new ArgumentException("Unknown command")
        };
    }

    private async Task<RentalDto> StartTrip()
    {
        var rental = await Reserve();
        await Run(new StartInspectionCommand(rental.Id, null, null));
        return await Run(new DriveCommand(rental.Id));
    }

    private async Task<Car> LoadCar()
    {
        await using var db = NewDb();
        return db.Cars.Single(c => c.Id == _carId);
    }

    [Fact]
    public async Task Whole_trip_drives_the_car_and_bills_the_customer()
    {
        var rental = await Reserve();
        Assert.Equal(RentalStatus.Reserved, rental.Status);
        Assert.Equal(CarStatus.Reserved, (await LoadCar()).Status);

        _clock.Advance(TimeSpan.FromMinutes(3));
        rental = await Run(new StartInspectionCommand(rental.Id, null, null));
        Assert.Equal(RentalStatus.Inspection, rental.Status);
        Assert.False((await _gateway.GetTelemetryAsync("SIM-1"))!.IsLocked);

        _clock.Advance(TimeSpan.FromMinutes(2));
        rental = await Run(new DriveCommand(rental.Id));
        Assert.True((await _gateway.GetTelemetryAsync("SIM-1"))!.IsEngineEnabled);

        _clock.Advance(TimeSpan.FromMinutes(1)); // the simulator drives ~500 m
        rental = await Run(new ParkCommand(rental.Id));
        var parked = (await _gateway.GetTelemetryAsync("SIM-1"))!;
        Assert.True(parked.IsLocked);
        Assert.False(parked.IsEngineEnabled);

        _clock.Advance(TimeSpan.FromMinutes(4));
        rental = await Run(new DriveCommand(rental.Id));
        _gateway.MoveTo("SIM-1", 42.8573, 74.6091); // Vefa Center: a fine place to finish
        _clock.Advance(TimeSpan.FromSeconds(1));
        rental = await Run(new FinishRentalCommand(rental.Id));

        Assert.Equal(RentalStatus.Completed, rental.Status);
        Assert.Equal(60 + 1, rental.DrivingSeconds);
        Assert.Equal(4 * 60, rental.ParkingSeconds);
        Assert.Equal((61 * 1200 + 240 * 300 + 30) / 60, rental.PriceTyiyn);

        var car = await LoadCar();
        Assert.Equal(CarStatus.Available, car.Status);
        Assert.Equal(42.8573, car.Latitude, 3); // it drove for one more second after being moved
        var final = (await _gateway.GetTelemetryAsync("SIM-1"))!;
        Assert.True(final.IsLocked);
        Assert.False(final.IsEngineEnabled);
    }

    [Fact]
    public async Task Trip_cannot_end_outside_the_operating_zone()
    {
        var rental = await StartTrip();
        _gateway.MoveTo("SIM-1", 42.95, 74.60); // north of the city

        var error = await Assert.ThrowsAsync<ConflictException>(() => Run(new FinishRentalCommand(rental.Id)));
        Assert.Contains("outside the service area", error.Message);

        await using var db = NewDb();
        Assert.Equal(RentalStatus.Driving, db.Rentals.Single().Status);
        Assert.True((await _gateway.GetTelemetryAsync("SIM-1"))!.IsEngineEnabled); // nothing was locked
    }

    [Fact]
    public async Task Trip_cannot_end_in_a_no_parking_zone()
    {
        var rental = await StartTrip();
        _gateway.MoveTo("SIM-1", 42.8765, 74.6037); // Ala-Too Square

        var error = await Assert.ThrowsAsync<ConflictException>(() => Run(new FinishRentalCommand(rental.Id)));
        Assert.Contains("Ala-Too Square", error.Message);
    }

    [Fact]
    public async Task Parking_with_an_open_door_is_refused_and_the_engine_keeps_running()
    {
        var rental = await StartTrip();
        _gateway.SetDoorsClosed("SIM-1", false);

        var error = await Assert.ThrowsAsync<ConflictException>(() => Run(new ParkCommand(rental.Id)));
        Assert.Contains("Close all doors", error.Message);
        Assert.True((await _gateway.GetTelemetryAsync("SIM-1"))!.IsEngineEnabled);

        _gateway.SetDoorsClosed("SIM-1", true);
        Assert.Equal(RentalStatus.Parked, (await Run(new ParkCommand(rental.Id))).Status);
    }

    [Fact]
    public async Task Customer_can_have_only_one_active_rental()
    {
        await Reserve();
        var error = await Assert.ThrowsAsync<ConflictException>(() => Reserve());
        Assert.Contains("already have an active rental", error.Message);
    }

    [Fact]
    public async Task Unapproved_customer_cannot_reserve()
    {
        var stranger = Guid.NewGuid();
        await using (var db = NewDb())
        {
            db.Users.Add(new User { Id = stranger, PhoneNumber = "+996555000009", CreatedAt = DateTime.UtcNow });
            db.SaveChanges();
        }

        await Assert.ThrowsAsync<ForbiddenException>(() => Reserve(stranger));
    }

    [Fact]
    public async Task When_two_customers_book_the_same_car_at_once_only_one_gets_it()
    {
        var second = Guid.NewGuid();
        await using (var setup = NewDb())
        {
            setup.Users.Add(Approved(second, "+996555000002"));
            setup.PaymentCards.Add(Card(second));
            setup.SaveChanges();
        }

        // The second request has already read the car as Available...
        await using var secondDb = NewDb();
        _ = secondDb.Cars.Single(c => c.Id == _carId);

        // ...when the first request books it.
        await Reserve();

        var error = await Assert.ThrowsAsync<ConflictException>(() =>
            new ReserveCarHandler(secondDb, new FixedUser(second), Ops(secondDb), Billing(secondDb), Settings)
                .Handle(new ReserveCarCommand(_carId), default));
        Assert.Contains("Someone else", error.Message);

        // The in-memory provider has no transactions, so the loser's rental row isn't rolled back here
        // the way it is in Postgres (checked in the end-to-end run). The car itself must stay with the winner.
        await using var check = NewDb();
        Assert.Equal(CarStatus.Reserved, check.Cars.Single().Status);
        Assert.Single(check.Rentals, r => r.UserId == _customer);
    }

    [Fact]
    public async Task Unused_reservation_expires_and_the_car_returns_to_the_map()
    {
        var rental = await Reserve();
        _clock.Advance(TimeSpan.FromMinutes(14));

        await using (var db = NewDb())
            Assert.Equal(0, await new ExpireReservationsHandler(db, Ops(db), Billing(db), _push).Handle(new(), default));

        _clock.Advance(TimeSpan.FromMinutes(1));
        await using (var db = NewDb())
            Assert.Equal(1, await new ExpireReservationsHandler(db, Ops(db), Billing(db), _push).Handle(new(), default));

        await using var check = NewDb();
        var expired = check.Rentals.Single(r => r.Id == rental.Id);
        Assert.Equal(RentalStatus.Cancelled, expired.Status);
        Assert.Equal(CancellationReason.ReservationExpired, expired.CancellationReason);
        Assert.Equal(0, expired.TotalPriceTyiyn);
        Assert.Equal(CarStatus.Available, check.Cars.Single().Status);
    }

    [Fact]
    public async Task Customer_must_be_next_to_the_car_to_unlock_it()
    {
        _settings.MaxUnlockDistanceMeters = 300;
        var rental = await Reserve();

        var far = await Assert.ThrowsAsync<ConflictException>(() =>
            Run(new StartInspectionCommand(rental.Id, 42.8551, 74.5866))); // Asia Mall, ~3 km away
        Assert.Contains("Come closer", far.Message);

        await Assert.ThrowsAsync<ConflictException>(() => Run(new StartInspectionCommand(rental.Id, null, null)));

        var near = await Run(new StartInspectionCommand(rental.Id, CarLat + 0.0005, CarLng)); // ~55 m
        Assert.Equal(RentalStatus.Inspection, near.Status);
    }

    [Fact]
    public async Task Cancelling_during_inspection_locks_the_car_again()
    {
        var rental = await Reserve();
        await Run(new StartInspectionCommand(rental.Id, null, null));

        var cancelled = await Run(new CancelRentalCommand(rental.Id));

        Assert.Equal(RentalStatus.Cancelled, cancelled.Status);
        Assert.True((await _gateway.GetTelemetryAsync("SIM-1"))!.IsLocked);
        Assert.Equal(CarStatus.Available, (await LoadCar()).Status);
    }

    [Fact]
    public async Task Simulated_car_drives_while_the_engine_is_on()
    {
        await StartTrip();
        var before = (await _gateway.GetTelemetryAsync("SIM-1"))!;

        _clock.Advance(TimeSpan.FromMinutes(10)); // 5 steps of 2 min → ~5 km at 30 km/h
        for (var i = 0; i < 5; i++)
        {
            await _gateway.GetTelemetryAsync("SIM-1");
            if (i < 4) _clock.Advance(TimeSpan.FromMinutes(2));
        }
        var after = (await _gateway.GetTelemetryAsync("SIM-1"))!;

        Assert.NotEqual((before.Latitude, before.Longitude), (after.Latitude, after.Longitude));
        Assert.InRange(after.OdometerKm - before.OdometerKm, 3, 6);
        Assert.True(after.EnergyLevel < before.EnergyLevel);
    }

    private class FixedUser(Guid id) : ICurrentUser
    {
        public Guid Id => id;
    }
}
