using Carsharing.Domain.Cars;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Notifications;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Carsharing.Domain.Zones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Carsharing.Application.Abstractions;

public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<UserDocument> UserDocuments { get; }
    DbSet<OtpCode> OtpCodes { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Car> Cars { get; }
    DbSet<Rental> Rentals { get; }
    DbSet<RentalEvent> RentalEvents { get; }
    DbSet<Zone> Zones { get; }
    DbSet<PaymentCard> PaymentCards { get; }
    DbSet<Payment> Payments { get; }
    DbSet<PushDevice> PushDevices { get; }
    DbSet<DamageReport> DamageReports { get; }
    DbSet<DamagePhoto> DamagePhotos { get; }
    DbSet<Fine> Fines { get; }

    ChangeTracker ChangeTracker { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
