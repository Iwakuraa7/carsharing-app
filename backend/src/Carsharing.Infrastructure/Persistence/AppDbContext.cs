using Carsharing.Application.Abstractions;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Notifications;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Carsharing.Domain.Zones;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Infrastructure.Persistence;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options), IApplicationDbContext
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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("postgis");

        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(u => u.PhoneNumber).IsUnique();
            e.HasIndex(u => new { u.VerificationStatus, u.SubmittedAt });
            e.Property(u => u.PhoneNumber).HasMaxLength(20);
            e.Property(u => u.FullName).HasMaxLength(150);
            e.Property(u => u.RejectionReason).HasMaxLength(500);
            e.Property(u => u.BlockReason).HasMaxLength(500);
            e.Property(u => u.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(u => u.VerificationStatus).HasConversion<string>().HasMaxLength(20);
            e.HasMany(u => u.Documents).WithOne().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<UserDocument>(e =>
        {
            // Ids are assigned in code. Without this, EF treats a new document added through
            // User.Documents as an existing row (UPDATE instead of INSERT).
            e.Property(d => d.Id).ValueGeneratedNever();
            e.HasIndex(d => new { d.UserId, d.Type }).IsUnique();
            e.Property(d => d.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(d => d.ObjectKey).HasMaxLength(300);
            e.Property(d => d.ContentType).HasMaxLength(50);
        });

        modelBuilder.Entity<OtpCode>(e =>
        {
            e.HasIndex(c => new { c.PhoneNumber, c.CreatedAt });
            e.Property(c => c.PhoneNumber).HasMaxLength(20);
            e.Property(c => c.CodeHash).HasMaxLength(64);
        });

        modelBuilder.Entity<RefreshToken>(e =>
        {
            e.HasIndex(t => t.TokenHash).IsUnique();
            e.HasIndex(t => t.UserId);
            e.Property(t => t.TokenHash).HasMaxLength(64);
            e.HasOne<User>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Car>(e =>
        {
            e.HasIndex(c => c.PlateNumber).IsUnique();
            e.HasIndex(c => c.TelematicsId).IsUnique();
            e.HasIndex(c => c.Status);
            e.Property(c => c.PlateNumber).HasMaxLength(20);
            e.Property(c => c.Make).HasMaxLength(50);
            e.Property(c => c.Model).HasMaxLength(50);
            e.Property(c => c.Color).HasMaxLength(30);
            e.Property(c => c.TelematicsId).HasMaxLength(50);
            // Status guards against races (two customers booking the same car, a booking vs. service mode):
            // an UPDATE only succeeds if the status is still what we read. Telemetry updates don't touch it,
            // so the 5-second position sync doesn't cause false conflicts the way a row version would.
            e.Property(c => c.Status).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
            e.Property(c => c.Class).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.Location).HasColumnType("geography (point, 4326)");
            e.HasIndex(c => c.Location).HasMethod("gist");
        });

        modelBuilder.Entity<Rental>(e =>
        {
            e.Property(r => r.Status).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken();
            e.Property(r => r.CancellationReason).HasConversion<string>().HasMaxLength(30);
            e.Property(r => r.StartLocation).HasColumnType("geography (point, 4326)");
            e.Property(r => r.EndLocation).HasColumnType("geography (point, 4326)");
            e.HasIndex(r => new { r.UserId, r.Status });
            e.HasIndex(r => r.ReservedAt);

            // Also a concurrency token: a rental is settled once, even if the request and the retry job race.
            e.Property(r => r.PaymentStatus).HasConversion<string>().HasMaxLength(20).IsConcurrencyToken()
                .HasDefaultValue(PaymentStatus.None).HasSentinel(PaymentStatus.None);
            e.Property(r => r.PaymentCardLabel).HasMaxLength(40);
            e.Property(r => r.DepositHoldReference).HasMaxLength(200);
            e.HasIndex(r => r.PaymentStatus).HasFilter("\"PaymentStatus\" IN ('Pending', 'Unpaid')");
            e.HasOne<PaymentCard>().WithMany().HasForeignKey(r => r.PaymentCardId).OnDelete(DeleteBehavior.Restrict);

            // At most one active rental per car and per customer, enforced by the database itself.
            const string active = "\"Status\" IN ('Reserved', 'Inspection', 'Driving', 'Parked')";
            e.HasIndex(r => r.CarId).IsUnique().HasFilter(active).HasDatabaseName("IX_Rentals_CarId_Active");
            e.HasIndex(r => r.UserId).IsUnique().HasFilter(active).HasDatabaseName("IX_Rentals_UserId_Active");
            e.HasOne<User>().WithMany().HasForeignKey(r => r.UserId);
            e.HasOne<Car>().WithMany().HasForeignKey(r => r.CarId);
        });

        modelBuilder.Entity<PaymentCard>(e =>
        {
            e.HasIndex(c => c.UserId);
            e.Property(c => c.ProviderToken).HasMaxLength(200);
            e.Property(c => c.Brand).HasMaxLength(20);
            e.Property(c => c.Last4).HasMaxLength(4);
            e.Ignore(c => c.Label);
            e.HasOne<User>().WithMany().HasForeignKey(c => c.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        // The ledger has no foreign keys to rentals: a refused deposit is logged for a booking that never existed.
        modelBuilder.Entity<Payment>(e =>
        {
            e.HasIndex(p => p.RentalId);
            e.HasIndex(p => p.CreatedAt);
            e.Property(p => p.Kind).HasConversion<string>().HasMaxLength(20);
            e.Property(p => p.ProviderReference).HasMaxLength(200);
            e.Property(p => p.Error).HasMaxLength(300);
            e.Property(p => p.Note).HasMaxLength(300);
            e.Ignore(p => p.IsMoneyIn);
            e.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(p => p.FineId);
        });

        modelBuilder.Entity<DamageReport>(e =>
        {
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.CarId);
            e.HasIndex(x => x.RentalId);
            e.Property(x => x.Area).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Description).HasMaxLength(DamageReport.MaxDescriptionLength);
            e.Property(x => x.ReviewNote).HasMaxLength(500);
            e.Ignore(x => x.IsOpen);
            e.HasOne<Car>().WithMany().HasForeignKey(x => x.CarId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.ReporterId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Photos).WithOne().HasForeignKey(p => p.ReportId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DamagePhoto>(e =>
        {
            e.Property(x => x.Id).ValueGeneratedNever(); // added to a tracked report, like RentalEvent
            e.Property(x => x.ObjectKey).HasMaxLength(200);
            e.Property(x => x.ContentType).HasMaxLength(50);
        });

        modelBuilder.Entity<Fine>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.Status });
            e.HasIndex(x => x.IssuedAt);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Description).HasMaxLength(Fine.MaxDescriptionLength);
            e.Property(x => x.CancelReason).HasMaxLength(Fine.MaxDescriptionLength);
            e.Property(x => x.PaymentReference).HasMaxLength(200);
            e.Property(x => x.Status).IsConcurrencyToken(); // paid by the customer while an operator cancels it
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<RentalEvent>(e =>
        {
            // Steps are added to a rental that is already tracked; with a pre-set key EF would otherwise
            // take them for existing rows and update instead of insert.
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => new { x.RentalId, x.At });
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Actor).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Rental>().WithMany(r => r.Events).HasForeignKey(x => x.RentalId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PushDevice>(e =>
        {
            e.HasIndex(d => d.Token).IsUnique();
            e.HasIndex(d => d.UserId);
            e.Property(d => d.Token).HasMaxLength(PushDevice.MaxTokenLength);
            e.Property(d => d.Platform).HasMaxLength(20);
            e.HasOne<User>().WithMany().HasForeignKey(d => d.UserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Zone>(e =>
        {
            e.Property(z => z.Name).HasMaxLength(100);
            e.Property(z => z.Type).HasConversion<string>().HasMaxLength(20);
            e.Property(z => z.Area).HasColumnType("geography (polygon, 4326)");
            e.HasIndex(z => z.Area).HasMethod("gist");
        });
    }
}
