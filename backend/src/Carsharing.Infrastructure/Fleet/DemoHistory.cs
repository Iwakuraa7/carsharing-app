using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Settings;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Infrastructure.Fleet;

/// <summary>
/// Development only: weeks of past trips by demo customers, so the reports and customer pages have
/// something to show. Every rental goes through the real <see cref="Rental"/> methods (so prices, timelines
/// and odometers add up) on stand-in copies of the cars, and its money is written to the ledger the way
/// BillingService would. The live cars themselves are not changed. Runs once: demo customers' phone
/// numbers start with +996500.
/// </summary>
public static class DemoHistory
{
    public const string PhonePrefix = "+996500";

    private static readonly string[] MaleNames =
        ["Aibek", "Nurlan", "Bakyt", "Timur", "Azamat", "Daniyar", "Erlan", "Ruslan", "Islam", "Marat"];

    private static readonly string[] FemaleNames =
        ["Aizada", "Aigerim", "Elnura", "Kanykei", "Meerim", "Asel", "Begimai", "Cholpon", "Aruuke", "Saltanat"];

    /// <summary>Surnames in the male form; women's take an "a" (Asanov, Asanova).</summary>
    private static readonly string[] Surnames =
    [
        "Asanov", "Bekov", "Toktogulov", "Sydykov", "Mamatov", "Abdyldaev", "Usenov", "Kadyrov",
        "Jumabekov", "Osmonov", "Ismailov", "Turdubaev"
    ];

    private static readonly string[] RefundReasons =
    [
        "The car was dirty inside.", "The app froze while ending the trip.", "Low fuel at the start of the trip.",
        "Goodwill: long wait for support."
    ];

    /// <summary>How likely a trip starts in each hour (Bishkek): commutes and evenings.</summary>
    private static readonly int[] HourWeights = [1, 1, 0, 0, 0, 1, 2, 5, 9, 8, 5, 5, 6, 6, 5, 5, 6, 8, 10, 10, 8, 6, 4, 2];

    public static async Task<int> SeedAsync(IApplicationDbContext db, RentalSettings settings, DateTime nowUtc, int days,
        CancellationToken ct)
    {
        if (days <= 0 || await db.Users.AnyAsync(u => u.PhoneNumber.StartsWith(PhonePrefix), ct)) return 0;
        var realCars = await db.Cars.AsNoTracking().ToListAsync(ct);
        if (realCars.Count == 0) return 0;

        var random = new Random(2026);
        var today = DateOnly.FromDateTime(nowUtc + TimeSpan.FromHours(6));
        var firstDay = today.AddDays(-days);

        // Customers: most signed up before the period, the rest during it (growth).
        var customers = new List<(User User, PaymentCard Card)>();
        for (var i = 1; i <= 70; i++)
        {
            var signedUp = i <= 30
                ? nowUtc.AddDays(-days - random.Next(1, 60))
                : nowUtc.AddDays(-days + (days - 1) * (i - 30) / 40.0).AddHours(random.Next(0, 12));
            var user = new User
            {
                Id = Guid.NewGuid(),
                PhoneNumber = $"{PhonePrefix}{i:000000}",
                FullName = DemoName(random),
                DateOfBirth = new DateOnly(random.Next(1975, 2003), random.Next(1, 13), random.Next(1, 28)),
                VerificationStatus = VerificationStatus.Approved,
                CreatedAt = signedUp,
                SubmittedAt = signedUp.AddMinutes(20),
                ReviewedAt = signedUp.AddHours(2)
            };
            var (brand, last4) = (i % 3) switch { 0 => ("Visa", "4242"), 1 => ("Mastercard", "4444"), _ => ("Elcart", "0008") };
            var card = new PaymentCard
            {
                Id = Guid.NewGuid(), UserId = user.Id, ProviderToken = $"fake_tok_ok_{Guid.NewGuid():N}",
                Brand = brand, Last4 = last4, ExpMonth = random.Next(1, 13), ExpYear = 2029, IsDefault = true,
                CreatedAt = signedUp.AddMinutes(30)
            };
            customers.Add((user, card));
        }
        // A couple of accounts with a history worth looking at.
        customers[3].User.Block("Left the car outside the zone three times.", nowUtc.AddDays(-2));
        customers[8].User.Block("Unpaid fine for a red-light camera.", nowUtc.AddDays(-5));

        db.Users.AddRange(customers.Select(c => c.User));
        db.PaymentCards.AddRange(customers.Select(c => c.Card));

        var odometer = realCars.ToDictionary(c => c.Id, c => Math.Max(0, c.OdometerKm - 1500));
        var busyUntil = realCars.ToDictionary(c => c.Id, _ => DateTime.MinValue);
        var rentals = new List<Rental>();
        var payments = new List<Payment>();

        for (var day = firstDay; day < today; day = day.AddDays(1))
        {
            var dayStartUtc = DateTime.SpecifyKind(day.ToDateTime(TimeOnly.MinValue) - TimeSpan.FromHours(6), DateTimeKind.Utc);
            var weekend = day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            var growth = (day.DayNumber - firstDay.DayNumber) / (double)days; // busier towards today
            var count = (int)Math.Round((weekend ? 16 : 11) * (0.7 + 0.6 * growth)) + random.Next(-2, 3);

            for (var n = 0; n < count; n++)
            {
                var start = dayStartUtc.AddHours(PickHour(random)).AddMinutes(random.Next(60)).AddSeconds(random.Next(60));
                var eligible = customers.Where(c => c.User.CreatedAt < start && !c.User.IsBlocked).ToList();
                if (eligible.Count == 0) continue;
                var (user, card) = eligible[random.Next(eligible.Count)];
                // People who don't pay don't book again.
                if (rentals.Any(r => r.UserId == user.Id && r.PaymentStatus == PaymentStatus.Unpaid)) continue;

                var free = realCars.Where(c => c.Status != CarStatus.Service && busyUntil[c.Id] < start).ToList();
                if (free.Count == 0) continue;
                var real = free[random.Next(free.Count)];

                var (rental, ledger, endsAt) = Simulate(random, settings, user, card, real, odometer, start);
                busyUntil[real.Id] = endsAt;
                rentals.Add(rental);
                payments.AddRange(ledger);
            }
        }

        db.Rentals.AddRange(rentals);
        db.Payments.AddRange(payments);
        await db.SaveChangesAsync(ct);
        db.ChangeTracker.Clear();
        return rentals.Count;
    }

    private static (Rental, List<Payment>, DateTime EndsAt) Simulate(Random random, RentalSettings settings, User user,
        PaymentCard card, Car real, Dictionary<Guid, int> odometer, DateTime t)
    {
        // A stand-in for the car, so the rental methods can change its status freely.
        var car = new Car
        {
            Id = real.Id, Class = real.Class, Status = CarStatus.Available, OdometerKm = odometer[real.Id],
            Location = real.Location.Copy() as NetTopologySuite.Geometries.Point ?? real.Location,
            Make = real.Make, Model = real.Model, PlateNumber = real.PlateNumber
        };
        var tariff = settings.TariffFor(car.Class);
        var rental = Rental.Reserve(user.Id, car, tariff, t);
        var deposit = settings.DepositTyiyn;
        var hold = $"fake_hold_ok_{deposit}_{Guid.NewGuid():N}";
        rental.AttachDeposit(card.Id, card.Label, hold, deposit);

        var ledger = new List<Payment> { Pay(rental, card, PaymentKind.Hold, deposit, hold, t) };
        var roll = random.NextDouble();

        if (roll < 0.07)
        {
            // Never came: the reservation ran out.
            t = rental.ReservationExpiresAt;
            rental.Cancel(car, CancellationReason.ReservationExpired, t);
        }
        else if (roll < 0.10)
        {
            t = t.AddMinutes(random.Next(1, 6));
            rental.Cancel(car, CancellationReason.ByCustomer, t);
        }
        else
        {
            t = t.AddMinutes(random.Next(2, 13));
            rental.StartInspection(car, t);
            t = t.AddMinutes(random.Next(1, 7)).AddSeconds(random.Next(60));
            rental.Drive(t);

            var legs = random.Next(1, 4);
            for (var leg = 0; leg < legs; leg++)
            {
                var minutes = random.Next(6, 28);
                t = t.AddMinutes(minutes).AddSeconds(random.Next(60));
                odometer[car.Id] += Math.Max(1, (int)Math.Round(minutes * (0.35 + random.NextDouble() * 0.2)));
                car.OdometerKm = odometer[car.Id];
                if (leg == legs - 1) break;
                rental.Park(t);
                t = t.AddMinutes(random.Next(3, 25));
                rental.Drive(t);
            }
            car.Location = Car.GeoPoint(42.835 + random.NextDouble() * 0.055, 74.560 + random.NextDouble() * 0.080);
            rental.Complete(car, t, random.NextDouble() < 0.02 ? RentalActor.Operator : RentalActor.Customer);
        }

        // Settle the way BillingService does.
        var total = rental.TotalPriceTyiyn;
        var at = t.AddSeconds(2);
        if (total == 0)
        {
            ledger.Add(Pay(rental, card, PaymentKind.Release, deposit, null, at));
        }
        else if (random.NextDouble() < 0.025)
        {
            ledger.Add(Fail(rental, card, PaymentKind.Capture, Math.Min(total, deposit), at));
            ledger.Add(Pay(rental, card, PaymentKind.Release, deposit, null, at));
            ledger.Add(Fail(rental, card, PaymentKind.Charge, total, at));
        }
        else
        {
            var fromDeposit = Math.Min(total, deposit);
            ledger.Add(Pay(rental, card, PaymentKind.Capture, fromDeposit, $"fake_pay_ok_{fromDeposit}_{Guid.NewGuid():N}", at));
            rental.RecordPayment(fromDeposit);
            if (total > fromDeposit)
            {
                var rest = total - fromDeposit;
                ledger.Add(Pay(rental, card, PaymentKind.Charge, rest, $"fake_pay_ok_{rest}_{Guid.NewGuid():N}", at.AddSeconds(1)));
                rental.RecordPayment(rest);
            }
        }
        rental.FinishSettlement();

        // Now and then an operator gives part of the money back.
        if (rental.PaymentStatus == PaymentStatus.Paid && random.NextDouble() < 0.03)
        {
            var source = ledger.Last(p => p.Succeeded && p.IsMoneyIn);
            var amount = Math.Max(100, source.AmountTyiyn * random.Next(2, 6) / 10);
            var refund = Pay(rental, card, PaymentKind.Refund, amount, $"fake_pay_ok_{amount}_{Guid.NewGuid():N}", at.AddHours(random.Next(2, 30)));
            refund.RefundOfId = source.Id;
            refund.Note = RefundReasons[random.Next(RefundReasons.Length)];
            ledger.Add(refund);
            rental.RecordRefund(amount);
        }

        return (rental, ledger, t);
    }

    private static string DemoName(Random random)
    {
        var surname = Surnames[random.Next(Surnames.Length)];
        return random.Next(2) == 0
            ? $"{MaleNames[random.Next(MaleNames.Length)]} {surname}"
            : $"{FemaleNames[random.Next(FemaleNames.Length)]} {surname}a";
    }

    private static int PickHour(Random random)
    {
        var pick = random.Next(HourWeights.Sum());
        for (var hour = 0; hour < 24; hour++)
        {
            pick -= HourWeights[hour];
            if (pick < 0) return hour;
        }
        return 18;
    }

    private static Payment Pay(Rental rental, PaymentCard card, PaymentKind kind, long amount, string? reference, DateTime at) => new()
    {
        Id = Guid.NewGuid(), UserId = rental.UserId, RentalId = rental.Id, CardId = card.Id, Kind = kind,
        Succeeded = true, AmountTyiyn = amount, ProviderReference = reference, CreatedAt = at
    };

    private static Payment Fail(Rental rental, PaymentCard card, PaymentKind kind, long amount, DateTime at) => new()
    {
        Id = Guid.NewGuid(), UserId = rental.UserId, RentalId = rental.Id, CardId = card.Id, Kind = kind,
        Succeeded = false, AmountTyiyn = amount, Error = "Insufficient funds.", CreatedAt = at
    };
}
