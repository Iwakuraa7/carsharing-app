using Carsharing.Application.Abstractions;
using Carsharing.Application.Features.Live;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Notifications;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Carsharing.Domain.Zones;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Microsoft.Extensions.Logging.Abstractions;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;

namespace Carsharing.Tests;

/// <summary>
/// In-memory database for handler tests. The in-memory provider has no PostGIS, so geometries are stored
/// as WKT text; spatial checks (Covers, Intersects) then run in .NET with NetTopologySuite, which gives
/// the same answers for the small polygons used here. Distance-in-metres queries still need the real database.
/// </summary>
public class TestDbContext(DbContextOptions<TestDbContext> options) : DbContext(options), IApplicationDbContext
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserDocument> UserDocuments => Set<UserDocument>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Car> Cars => Set<Car>();
    public DbSet<Rental> Rentals => Set<Rental>();
    public DbSet<RentalEvent> RentalEvents => Set<RentalEvent>();
    public DbSet<Zone> Zones => Set<Zone>();
    public DbSet<PaymentCard> PaymentCards => Set<PaymentCard>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PushDevice> PushDevices => Set<PushDevice>();
    public DbSet<DamageReport> DamageReports => Set<DamageReport>();
    public DbSet<DamagePhoto> DamagePhotos => Set<DamagePhoto>();
    public DbSet<Fine> Fines => Set<Fine>();

    public static TestDbContext Create() => Create(Guid.NewGuid().ToString());

    /// <summary>Contexts created with the same name share one database (to simulate two requests at once).</summary>
    /// <param name="live">If given, saves publish live events to it, as AppDbContext does in the API.</param>
    public static TestDbContext Create(string databaseName, ILiveUpdates? live = null)
    {
        var options = new DbContextOptionsBuilder<TestDbContext>().UseInMemoryDatabase(databaseName);
        if (live is not null)
            options.AddInterceptors(new LiveUpdatesInterceptor(live, NullLogger<LiveUpdatesInterceptor>.Instance));
        return new TestDbContext(options.Options);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasMany(u => u.Documents).WithOne().HasForeignKey(d => d.UserId);
        modelBuilder.Entity<UserDocument>().Property(d => d.Id).ValueGeneratedNever(); // same as AppDbContext
        modelBuilder.Entity<DamageReport>().HasMany(x => x.Photos).WithOne().HasForeignKey(p => p.ReportId);
        modelBuilder.Entity<DamageReport>().Ignore(x => x.IsOpen);
        modelBuilder.Entity<DamagePhoto>().Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.Entity<Fine>().Property(x => x.Status).IsConcurrencyToken();

        modelBuilder.Entity<Car>(e =>
        {
            e.Property(c => c.Location).HasConversion(Wkt<Point>());
            e.Property(c => c.Status).IsConcurrencyToken(); // same as AppDbContext
        });
        modelBuilder.Entity<Rental>(e =>
        {
            e.Property(r => r.StartLocation).HasConversion(Wkt<Point>());
            e.Property(r => r.EndLocation).HasConversion(Wkt<Point>());
            e.Property(r => r.Status).IsConcurrencyToken();
            e.Property(r => r.PaymentStatus).IsConcurrencyToken();
        });
        modelBuilder.Entity<RentalEvent>().Property(x => x.Id).ValueGeneratedNever(); // same as AppDbContext
        modelBuilder.Entity<PaymentCard>().Ignore(c => c.Label);
        modelBuilder.Entity<Payment>().Ignore(p => p.IsMoneyIn);
        modelBuilder.Entity<Zone>().Property(z => z.Area).HasConversion(Wkt<Polygon>());
    }

    private static ValueConverter<T, string> Wkt<T>() where T : Geometry =>
        new(g => g.AsText(), s => ReadWkt<T>(s));

    private static T ReadWkt<T>(string wkt) where T : Geometry
    {
        var geometry = (T)new WKTReader().Read(wkt);
        geometry.SRID = 4326;
        return geometry;
    }
}
