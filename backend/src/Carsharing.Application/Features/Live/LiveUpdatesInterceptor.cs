using Carsharing.Application.Abstractions;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Carsharing.Application.Features.Live;

/// <summary>
/// Publishes live events for whatever a save changed: rentals, cars and account reviews. Hooking the save
/// itself means every path is covered (customer actions, operators, expiry and payment jobs, telemetry)
/// and nothing is announced unless it was really stored. Publishing never fails the save.
/// </summary>
/// <remarks>Scoped, like the DbContext it is attached to: it remembers the changes between "saving" and "saved".</remarks>
public sealed class LiveUpdatesInterceptor(ILiveUpdates live, ILogger<LiveUpdatesInterceptor> logger)
    : SaveChangesInterceptor
{
    private Changes? _pending;

    private sealed record Changes(List<RentalChanged> Rentals, List<CarLive> Cars, List<CarStatusChanged> CarStatuses,
        List<AccountChanged> Accounts, List<FineChanged> Fines, List<DamageChanged> Damage)
    {
        public bool IsEmpty => Rentals.Count == 0 && Cars.Count == 0 && Accounts.Count == 0 && Fines.Count == 0 &&
                               Damage.Count == 0;
    }

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        _pending = Collect(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        _pending = Collect(eventData.Context);
        return ValueTask.FromResult(result);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        PublishAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(SaveChangesCompletedEventData eventData, int result,
        CancellationToken cancellationToken = default)
    {
        await PublishAsync(eventData.Context, cancellationToken);
        return result;
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData) => _pending = null;

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        _pending = null;
        return Task.CompletedTask;
    }

    private static Changes? Collect(DbContext? context)
    {
        if (context is null) return null;
        context.ChangeTracker.DetectChanges();

        var changes = new Changes([], [], [], [], [], []);
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified)) continue;
            var added = entry.State == EntityState.Added;

            switch (entry.Entity)
            {
                case Rental r:
                    changes.Rentals.Add(new RentalChanged(r.Id, r.UserId, r.CarId, r.Status, r.PaymentStatus));
                    break;

                case Car c:
                    changes.Cars.Add(CarLive.From(c));
                    if (added || Changed(entry, nameof(Car.Status)))
                        changes.CarStatuses.Add(new CarStatusChanged(c.Id, c.Status));
                    break;

                case User u when !added && (Changed(entry, nameof(User.VerificationStatus)) ||
                                            Changed(entry, nameof(User.BlockedAt))):
                    changes.Accounts.Add(new AccountChanged(u.Id, u.VerificationStatus, u.IsBlocked));
                    break;

                case Fine f:
                    changes.Fines.Add(new FineChanged(f.Id, f.UserId, f.Status));
                    break;

                case DamageReport d:
                    changes.Damage.Add(new DamageChanged(d.Id, d.CarId, d.Status));
                    break;
            }
        }
        return changes.IsEmpty ? null : changes;
    }

    private static bool Changed(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry entry, string property)
    {
        var p = entry.Property(property);
        return !Equals(p.OriginalValue, p.CurrentValue);
    }

    private async Task PublishAsync(DbContext? context, CancellationToken ct)
    {
        var changes = _pending;
        _pending = null;
        if (changes is null || context is null) return;

        try
        {
            foreach (var rental in changes.Rentals)
            {
                await live.ToUserAsync(rental.UserId, LiveEvents.RentalChanged, rental, ct);
                await live.ToOperatorsAsync(LiveEvents.RentalChanged, rental, ct);
            }

            foreach (var account in changes.Accounts)
            {
                await live.ToUserAsync(account.UserId, LiveEvents.AccountChanged, account, ct);
                await live.ToOperatorsAsync(LiveEvents.AccountChanged, account, ct);
            }

            foreach (var fine in changes.Fines)
            {
                await live.ToUserAsync(fine.UserId, LiveEvents.FineChanged, fine, ct);
                await live.ToOperatorsAsync(LiveEvents.FineChanged, fine, ct);
            }

            foreach (var damage in changes.Damage)
                await live.ToOperatorsAsync(LiveEvents.DamageChanged, damage, ct);

            if (changes.Cars.Count == 0) return;
            await live.ToOperatorsAsync(LiveEvents.CarsChanged, changes.Cars, ct);
            foreach (var status in changes.CarStatuses)
                await live.ToEveryoneAsync(LiveEvents.CarStatusChanged, status, ct);
            await PublishRentedCarPositionsAsync(context, changes, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Publishing live updates failed");
        }
    }

    /// <summary>
    /// The customer sees their own car move. Only the renter gets the position of a rented car: where a
    /// customer drives is nobody else's business (operators excepted).
    /// </summary>
    private async Task PublishRentedCarPositionsAsync(DbContext context, Changes changes, CancellationToken ct)
    {
        var rented = changes.Cars.Where(c => c.Status is CarStatus.Reserved or CarStatus.InRental).ToList();
        if (rented.Count == 0) return;

        var carIds = rented.Select(c => c.Id).ToList();
        var renters = await context.Set<Rental>().AsNoTracking()
            .Where(r => carIds.Contains(r.CarId) && Rental.ActiveStatuses.Contains(r.Status))
            .Select(r => new { r.Id, r.CarId, r.UserId })
            .ToDictionaryAsync(r => r.CarId, ct);

        foreach (var car in rented)
        {
            if (!renters.TryGetValue(car.Id, out var rental)) continue;
            await live.ToUserAsync(rental.UserId, LiveEvents.RentalCarMoved,
                new RentalCarMoved(rental.Id, car.Id, car.Latitude, car.Longitude, car.EnergyLevel, car.EstimatedRangeKm), ct);
        }
    }
}
