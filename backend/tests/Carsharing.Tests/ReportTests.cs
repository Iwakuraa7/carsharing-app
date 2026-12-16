using System.Text;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Admin.Customers;
using Carsharing.Application.Features.Admin.Reports;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Carsharing.Infrastructure.Fleet;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Tests;

/// <summary>Reports, CSV export and the customer list, over a small hand-made history.</summary>
public class ReportTests
{
    private static readonly Tariff Economy = new(1200, 300, 15, 7); // 12 som/min driving, 3 parked

    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly Car _car = new()
    {
        Id = Guid.NewGuid(), PlateNumber = "01KG100AAA", Make = "Kia", Model = "Rio", Class = CarClass.Economy,
        TelematicsId = "SIM-1", Status = CarStatus.Available, OdometerKm = 10_000, Location = Car.GeoPoint(42.87, 74.60)
    };
    private readonly User _old = Customer("+996555000001", "Doe, John", new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc));
    private readonly User _new = Customer("+996555000002", "=HYPERLINK(\"x\")", new DateTime(2026, 12, 10, 2, 0, 0, DateTimeKind.Utc));

    private static DateTime Utc(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, DateTimeKind.Utc);

    private static User Customer(string phone, string name, DateTime createdAt) => new()
    {
        Id = Guid.NewGuid(), PhoneNumber = phone, FullName = name, VerificationStatus = VerificationStatus.Approved,
        CreatedAt = createdAt
    };

    private TestDbContext NewDb() => TestDbContext.Create(_dbName);

    // A trip: booked at `start`, unlocked 5 min later, driven 5 min after that for `minutes`.
    private Rental Trip(User user, DateTime start, int minutes, bool pay = true, long refund = 0)
    {
        var rental = Rental.Reserve(user.Id, _car, Economy, start);
        rental.AttachDeposit(Guid.NewGuid(), "Visa •• 4242", "fake_hold_ok_30000_x", 30_000);
        rental.StartInspection(_car, start.AddMinutes(5));
        rental.Drive(start.AddMinutes(10));
        _car.OdometerKm += minutes / 2;
        rental.Complete(_car, start.AddMinutes(10 + minutes));
        if (pay) rental.RecordPayment(rental.TotalPriceTyiyn);
        rental.FinishSettlement();
        if (refund > 0) rental.RecordRefund(refund);
        return rental;
    }

    private Rental Expired(User user, DateTime start)
    {
        var rental = Rental.Reserve(user.Id, _car, Economy, start);
        rental.Cancel(_car, CancellationReason.ReservationExpired, start.AddMinutes(15));
        return rental;
    }

    // The report period is Dec 10-11 (Bishkek); the previous period is Dec 8-9.
    private (Rental A, Rental B, Rental C, Rental D, Rental E) Seed()
    {
        var a = Trip(_old, Utc(10, 5), 30);                    // ends 05:40 UTC = 11:40 Dec 10 in Bishkek, 360 som
        var b = Trip(_new, Utc(10, 18, 50), 30, refund: 10_000); // ends 19:30 UTC = 01:30 Dec 11 in Bishkek
        var c = Expired(_old, Utc(10, 9));
        var d = Trip(_old, Utc(8, 6), 10);                     // previous period, 120 som
        var e = Trip(_new, Utc(11, 4, 50), 10, pay: false);    // the bank refused: 120 som owed
        using var db = NewDb();
        db.Users.AddRange(_old, _new);
        db.Cars.Add(_car);
        db.Rentals.AddRange(a, b, c, d, e);
        db.SaveChanges();
        return (a, b, c, d, e);
    }

    private async Task<ReportDto> Report(int fromDay = 10, int toDay = 11)
    {
        await using var db = NewDb();
        return await new GetReportHandler(db).Handle(new GetReportQuery(new DateOnly(2026, 12, fromDay), new DateOnly(2026, 12, toDay)), default);
    }

    [Fact]
    public async Task Totals_count_rentals_in_the_Bishkek_day_they_ended()
    {
        Seed();
        var report = await Report();

        Assert.Equal(3, report.Totals.Trips);             // A, B, E
        Assert.Equal(1, report.Totals.Cancelled);         // C
        Assert.Equal(36_000 + 26_000, report.Totals.RevenueTyiyn); // E brought nothing, B was partly refunded
        Assert.Equal(10_000, report.Totals.RefundsTyiyn);
        Assert.Equal(12_000, report.OutstandingDebtTyiyn);
        Assert.Equal((30 + 30 + 10) * 60 / 3, report.Totals.AvgTripSeconds);
        Assert.Equal((36_000 + 36_000 + 12_000) / 3, report.Totals.AvgTripPriceTyiyn);
        Assert.Equal(2, report.Totals.ActiveCustomers);
        Assert.Equal(1, report.Totals.NewCustomers);      // _new signed up on Dec 10

        // B ended at 19:30 UTC, which is already Dec 11 in Bishkek.
        Assert.Equal([new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 11)], report.Days.Select(d => d.Date));
        Assert.Equal((1, 1, 36_000L, 1), (report.Days[0].Trips, report.Days[0].Cancelled, report.Days[0].RevenueTyiyn, report.Days[0].NewCustomers));
        Assert.Equal((2, 0, 26_000L), (report.Days[1].Trips, report.Days[1].Cancelled, report.Days[1].RevenueTyiyn));

        // Trip starts by Bishkek hour: A 11:10, B 01:00, E 11:00.
        Assert.Equal(2, report.TripStartsByHour[11]);
        Assert.Equal(1, report.TripStartsByHour[1]);
        Assert.Equal(3, report.TripStartsByHour.Sum());

        // With the customer from unlocking to the end: 35 + 35 + 15 minutes of 2 days with one car.
        var expected = Math.Round((35 + 35 + 15) * 60 / (2 * 86_400.0) * 100, 1);
        Assert.Equal(expected, report.Totals.UtilizationPercent);
        var car = Assert.Single(report.Cars);
        Assert.Equal((3, 62_000L, expected), (car.Trips, car.RevenueTyiyn, car.UtilizationPercent));
        Assert.Equal(3, report.Classes.Single(c => c.Class == CarClass.Economy).Trips);
    }

    [Fact]
    public async Task The_previous_period_of_the_same_length_is_there_to_compare()
    {
        Seed();
        var previous = (await Report()).Previous;
        Assert.Equal(1, previous.Trips);
        Assert.Equal(12_000, previous.RevenueTyiyn);
        Assert.Equal(0, previous.NewCustomers);
    }

    [Fact]
    public void Periods_must_be_in_order_and_at_most_a_year()
    {
        var validator = new ReportPeriodValidator();
        Assert.False(validator.Validate(new GetReportQuery(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 9))).IsValid);
        Assert.False(validator.Validate(new GetReportQuery(new DateOnly(2025, 1, 1), new DateOnly(2026, 12, 9))).IsValid);
        Assert.True(validator.Validate(new GetReportQuery(new DateOnly(2026, 12, 9), new DateOnly(2026, 12, 9))).IsValid);
    }

    [Fact]
    public async Task Csv_has_one_safe_row_per_rental_in_Bishkek_time()
    {
        var (_, b, _, _, _) = Seed();
        await using var db = NewDb();
        var csv = await new ExportRentalsCsvHandler(db).Handle(
            new ExportRentalsCsvQuery(new DateOnly(2026, 12, 10), new DateOnly(2026, 12, 11)), default);

        Assert.Equal("rentals-2026-12-10-to-2026-12-11.csv", csv.FileName);
        Assert.Equal(Encoding.UTF8.GetPreamble(), csv.Content[..3]); // Excel needs it for Cyrillic
        var lines = Encoding.UTF8.GetString(csv.Content[3..]).TrimEnd().Split(Environment.NewLine);
        Assert.Equal(1 + 4, lines.Length);
        Assert.StartsWith("Rental,Booked (Bishkek),Ended (Bishkek)", lines[0]);

        var row = lines.Single(l => l.StartsWith(b.Id.ToString()));
        Assert.Contains(",2026-12-11 01:30,Completed,", row);
        Assert.Contains("\"'=HYPERLINK(\"\"x\"\")\"", row); // quoted, and not a formula
        Assert.Contains(",360.00,360.00,100.00,Paid", row);
        Assert.Contains("\"Doe, John\"", lines.First(l => l.Contains("ReservationExpired")));
    }

    [Theory]
    [InlineData("plain", "plain")]
    [InlineData("a,b", "\"a,b\"")]
    [InlineData("-5", "-5")]
    [InlineData("-cmd", "'-cmd")]
    [InlineData("+996555000001", "+996555000001")]
    public void Csv_cells_are_escaped(string value, string expected) =>
        Assert.Equal(expected, ExportRentalsCsvHandler.Escape(value));

    [Fact]
    public async Task Customer_list_shows_totals_and_filters()
    {
        Seed();
        var blocked = Customer("+996555000003", "Blocked Person", Utc(2, 8));
        blocked.Block("Fraud", Utc(9, 8));
        await using (var db = NewDb())
        {
            db.Users.AddRange(blocked, new User { Id = Guid.NewGuid(), PhoneNumber = "+996700000001", Role = UserRole.Admin });
            await db.SaveChangesAsync();
        }

        async Task<List<CustomerListItem>> List(string? search = null, CustomerFilter filter = CustomerFilter.All,
            CustomerSort sort = CustomerSort.Newest)
        {
            await using var db = NewDb();
            return (await new GetCustomersHandler(db).Handle(new GetCustomersQuery(search, filter, sort), default)).Items.ToList();
        }

        // _old: A 360 + D 120 som. _new: B 360 - 100 refunded, and E is owed.
        var all = await List(sort: CustomerSort.MostSpent);
        Assert.Equal([_old.Id, _new.Id, blocked.Id], all.Select(c => c.Id)); // admins are not customers
        Assert.Equal((2, 48_000L, 0L), (all[0].Trips, all[0].SpentTyiyn, all[0].DebtTyiyn));
        Assert.Equal((2, 26_000L, 12_000L), (all[1].Trips, all[1].SpentTyiyn, all[1].DebtTyiyn));
        Assert.True(all[2].IsBlocked);

        Assert.Equal([_new.Id], (await List(filter: CustomerFilter.WithDebt)).Select(c => c.Id));
        Assert.Equal([blocked.Id], (await List(filter: CustomerFilter.Blocked)).Select(c => c.Id));
        Assert.Equal([_old.Id], (await List("doe")).Select(c => c.Id));
        Assert.Equal([_old.Id], (await List("555 000 001")).Select(c => c.Id));
        // Both have 2 trips: the newer sign-up comes first.
        Assert.Equal([_new.Id, _old.Id, blocked.Id], (await List(sort: CustomerSort.MostTrips)).Select(c => c.Id));
    }

    [Fact]
    public async Task Demo_history_is_consistent_and_seeded_once()
    {
        var now = Utc(16, 6);
        using (var db = NewDb())
        {
            db.Cars.AddRange(DemoFleet.Cars());
            db.SaveChanges();
        }

        await using (var db = NewDb())
            Assert.InRange(await DemoHistory.SeedAsync(db, new RentalSettings(), now, 14, default), 100, 400);
        await using (var db = NewDb())
            Assert.Equal(0, await DemoHistory.SeedAsync(db, new RentalSettings(), now, 14, default));

        await using var check = NewDb();
        Assert.All(check.Cars.ToList(), c => Assert.NotEqual(CarStatus.Reserved, c.Status)); // the live cars are untouched
        var rentals = check.Rentals.ToList();
        var ledger = check.Payments.ToList().ToLookup(p => p.RentalId);
        Assert.All(rentals, r =>
        {
            Assert.True(r.EndedAt < now);
            // Postgres refuses timestamps that aren't marked UTC.
            Assert.Equal(DateTimeKind.Utc, r.ReservedAt.Kind);
            Assert.Equal(DateTimeKind.Utc, r.EndedAt!.Value.Kind);
            var money = ledger[r.Id].Where(p => p.Succeeded).ToList();
            var taken = money.Where(p => p.Kind is PaymentKind.Capture or PaymentKind.Charge).Sum(p => p.AmountTyiyn);
            Assert.Equal(r.PaidTyiyn, taken);
            Assert.Equal(r.RefundedTyiyn, money.Where(p => p.Kind == PaymentKind.Refund).Sum(p => p.AmountTyiyn));
            Assert.Contains(r.PaymentStatus, new[] { PaymentStatus.Paid, PaymentStatus.Unpaid, PaymentStatus.NothingDue });
        });
        Assert.Contains(rentals, r => r.PaymentStatus == PaymentStatus.Unpaid);
        Assert.Equal(rentals.Count * 2, check.RentalEvents.Count(e => e.Type == RentalEventType.Reserved
            || e.Type == RentalEventType.Completed || e.Type == RentalEventType.Cancelled));

        // The same car is never out twice at the same time.
        foreach (var car in rentals.GroupBy(r => r.CarId))
        {
            var ordered = car.OrderBy(r => r.ReservedAt).ToList();
            for (var i = 1; i < ordered.Count; i++) Assert.True(ordered[i].ReservedAt > ordered[i - 1].EndedAt);
        }
    }
}
