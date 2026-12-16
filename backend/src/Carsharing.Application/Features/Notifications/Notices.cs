using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Rentals;

namespace Carsharing.Application.Features.Notifications;

/// <summary>
/// The texts of the push notifications, in one place. Each one is for something that happens while the app
/// may be closed: running out of time, an operator's decision, a payment problem.
/// </summary>
public static class Notices
{
    private static string CarName(Car car) => $"{car.Make} {car.Model}";

    private static Dictionary<string, string> ForRental(Rental rental, string kind) =>
        new() { ["kind"] = kind, ["rentalId"] = rental.Id.ToString() };

    public static PushMessage ReservationEndingSoon(Rental rental, Car car, DateTime now)
    {
        var minutes = Math.Max(1, (int)Math.Ceiling((rental.ReservationExpiresAt - now).TotalMinutes));
        return new PushMessage(
            $"{minutes} min left to reach the car",
            $"Your free reservation of the {CarName(car)} ({car.PlateNumber}) ends soon. Unlock it in the app to keep it.",
            ForRental(rental, "reservation_ending"));
    }

    public static PushMessage ReservationExpired(Rental rental, Car car) => new(
        "Reservation expired",
        $"The {CarName(car)} is back on the map and your deposit has been released.",
        ForRental(rental, "reservation_expired"));

    public static PushMessage EndedByOperator(Rental rental, Car car) => new(
        "An operator ended your rental",
        rental.Status == RentalStatus.Completed
            ? $"Your trip in the {CarName(car)} has been finished. Total: {Money.Format(rental.TotalPriceTyiyn)}."
            : $"Your reservation of the {CarName(car)} has been cancelled.",
        ForRental(rental, "ended_by_operator"));

    public static PushMessage PaymentFailed(Rental rental) => new(
        "Payment failed",
        $"We couldn't charge {Money.Format(rental.AmountDueTyiyn)} for your trip. Pay in Account → Payment to book again.",
        ForRental(rental, "payment_failed"));

    public static PushMessage Refunded(Rental rental, long amountTyiyn) => new(
        "Refund issued",
        $"{Money.Format(amountTyiyn)} is on its way back to your card. Banks take up to a few days to show it.",
        ForRental(rental, "refund"));

    public static PushMessage AccountBlocked(string reason) => new(
        "Your account is blocked",
        $"{reason} You can't book cars until support unblocks it.",
        new Dictionary<string, string> { ["kind"] = "account_blocked" });

    public static PushMessage AccountUnblocked() => new(
        "Your account is active again",
        "You can book cars again. Drive safe!",
        new Dictionary<string, string> { ["kind"] = "account_unblocked" });

    public static PushMessage AccountApproved() => new(
        "You're approved!",
        "Your documents have been checked. Find a car nearby and start driving.",
        new Dictionary<string, string> { ["kind"] = "account_approved" });

    public static PushMessage AccountRejected(string reason) => new(
        "Documents need another look",
        reason,
        new Dictionary<string, string> { ["kind"] = "account_rejected" });

    private static Dictionary<string, string> ForFine(Fine fine, string kind) =>
        new() { ["kind"] = kind, ["fineId"] = fine.Id.ToString() };

    public static PushMessage FineIssued(Fine fine) => fine.Status == FineStatus.Paid
        ? new PushMessage(
            $"Fine: {Money.Format(fine.AmountTyiyn)}",
            $"{fine.Description} It has been charged to your card.",
            ForFine(fine, "fine"))
        : new PushMessage(
            $"Fine to pay: {Money.Format(fine.AmountTyiyn)}",
            $"{fine.Description} We couldn't charge your card. Pay it in Account → Payment to book again.",
            ForFine(fine, "fine"));

    public static PushMessage FineCancelled(Fine fine, bool refunded) => new(
        "Fine cancelled",
        refunded
            ? $"Your {Money.Format(fine.AmountTyiyn)} fine was cancelled and the money is on its way back to your card."
            : $"Your {Money.Format(fine.AmountTyiyn)} fine was cancelled. You don't need to pay it.",
        ForFine(fine, "fine"));
}
