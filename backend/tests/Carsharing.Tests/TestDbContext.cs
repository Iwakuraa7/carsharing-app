using Carsharing.Application.Abstractions;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Carsharing.Domain.Zones;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Tests;

/// <summary>
/// In-memory database for handler tests. Cars, rentals and zones are left out because their
/// PostGIS geometry columns only work with the real Npgsql provider.
/// </summary>
public class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options), IApplicationDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserDocument> UserDocuments => Set<UserDocument>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Car> Cars => throw new NotSupportedException();
    public DbSet<Rental> Rentals => throw new NotSupportedException();
    public DbSet<Zone> Zones => throw new NotSupportedException();

    public static TestDbContext Create() =>
        new(new DbContextOptionsBuilder<TestDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Ignore<Car>();
        modelBuilder.Ignore<Rental>();
        modelBuilder.Ignore<Zone>();
        modelBuilder.Entity<User>().HasMany(u => u.Documents).WithOne().HasForeignKey(d => d.UserId);
        modelBuilder.Entity<UserDocument>().Property(d => d.Id).ValueGeneratedNever(); // same as AppDbContext
    }
}
