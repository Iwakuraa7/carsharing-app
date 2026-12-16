using Carsharing.Domain.Cars;
using Carsharing.Domain.Rentals;

namespace Carsharing.Application.Common.Settings;

public class RentalSettings
{
    public const string SectionName = "Rentals";

    public int FreeReservationMinutes { get; set; } = 15;
    public int FreeInspectionMinutes { get; set; } = 7;

    /// <summary>How close (metres) the customer must be to unlock the car. 0 turns the check off (development).</summary>
    public int MaxUnlockDistanceMeters { get; set; } = 300;

    /// <summary>Blocked on the customer's card when booking; the trip is paid from it, the rest is released.</summary>
    public decimal DepositSom { get; set; } = 300;

    public long DepositTyiyn => (long)Math.Round(DepositSom * 100);

    /// <summary>A push notification is sent this many minutes before a free reservation runs out. 0 turns it off.</summary>
    public int ReminderMinutesBefore { get; set; } = 3;

    /// <summary>Per-minute prices in som, by car class.</summary>
    public Dictionary<CarClass, ClassRates> Rates { get; set; } = new()
    {
        [CarClass.Economy] = new() { DrivingSomPerMinute = 12, ParkingSomPerMinute = 3 },
        [CarClass.Comfort] = new() { DrivingSomPerMinute = 16, ParkingSomPerMinute = 4 },
        [CarClass.Electric] = new() { DrivingSomPerMinute = 14, ParkingSomPerMinute = 3 }
    };

    public Tariff TariffFor(CarClass carClass)
    {
        var rates = Rates.TryGetValue(carClass, out var r) ? r : Rates[CarClass.Economy];
        return new Tariff(
            DrivingRateTyiynPerMinute: (long)Math.Round(rates.DrivingSomPerMinute * 100),
            ParkingRateTyiynPerMinute: (long)Math.Round(rates.ParkingSomPerMinute * 100),
            FreeReservationMinutes,
            FreeInspectionMinutes);
    }

    public class ClassRates
    {
        public decimal DrivingSomPerMinute { get; set; }
        public decimal ParkingSomPerMinute { get; set; }
    }
}
