using Carsharing.Application.Abstractions;
using Carsharing.Domain.Cars;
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
    public DbSet<Zone> Zones => Set<Zone>();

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
            e.Property(c => c.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.Class).HasConversion<string>().HasMaxLength(20);
            e.Property(c => c.Location).HasColumnType("geography (point, 4326)");
            e.HasIndex(c => c.Location).HasMethod("gist");
        });

        modelBuilder.Entity<Rental>(e =>
        {
            e.Property(r => r.Status).HasConversion<string>();
            e.HasIndex(r => new { r.UserId, r.Status });
            e.HasOne<User>().WithMany().HasForeignKey(r => r.UserId);
            e.HasOne<Car>().WithMany().HasForeignKey(r => r.CarId);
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
