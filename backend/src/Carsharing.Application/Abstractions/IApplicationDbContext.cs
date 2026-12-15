using Carsharing.Domain.Cars;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Carsharing.Domain.Zones;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Abstractions;

public interface IApplicationDbContext
{
    DbSet<User> Users { get; }
    DbSet<UserDocument> UserDocuments { get; }
    DbSet<OtpCode> OtpCodes { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<Car> Cars { get; }
    DbSet<Rental> Rentals { get; }
    DbSet<Zone> Zones { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
