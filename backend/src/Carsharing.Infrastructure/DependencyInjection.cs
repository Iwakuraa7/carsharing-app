using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Settings;
using Carsharing.Infrastructure.Auth;
using Carsharing.Infrastructure.Fleet;
using Carsharing.Infrastructure.Payments;
using Carsharing.Infrastructure.Persistence;
using Carsharing.Infrastructure.Sms;
using Carsharing.Infrastructure.Storage;
using Carsharing.Infrastructure.Telematics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Minio;

namespace Carsharing.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options =>
            options.UseNpgsql(
                configuration.GetConnectionString("Default"),
                npgsql => npgsql.UseNetTopologySuite()));
        services.AddScoped<IApplicationDbContext>(sp => sp.GetRequiredService<AppDbContext>());

        services.AddOptions<JwtSettings>()
            .Bind(configuration.GetSection(JwtSettings.SectionName))
            .Validate(s => s.SigningKey.Length >= 32, "Jwt:SigningKey must be at least 32 characters.")
            .ValidateOnStart();
        services.Configure<OtpSettings>(configuration.GetSection(OtpSettings.SectionName));
        services.Configure<AdminSettings>(configuration.GetSection(AdminSettings.SectionName));
        services.Configure<StorageSettings>(configuration.GetSection(StorageSettings.SectionName));

        services.AddSingleton<ITokenService, JwtTokenService>();

        services.AddSingleton<IMinioClient>(sp =>
        {
            var s = sp.GetRequiredService<IOptions<StorageSettings>>().Value;
            return new MinioClient()
                .WithEndpoint(s.Endpoint)
                .WithCredentials(s.AccessKey, s.SecretKey)
                .WithSSL(s.UseSsl)
                .Build();
        });
        services.AddScoped<IFileStorage, MinioFileStorage>();
        services.AddHostedService<EnsureBucketHostedService>();

        // Swap these for real implementations when hardware / a bank / an SMS provider is available.
        services.AddSingleton<ISmsSender, LoggingSmsSender>();
        services.AddSingleton<SimulatedCarGateway>();
        services.AddSingleton<ICarGateway>(sp => sp.GetRequiredService<SimulatedCarGateway>());
        services.AddSingleton<IPaymentProvider, FakePaymentProvider>();

        services.Configure<FleetSettings>(configuration.GetSection(FleetSettings.SectionName));
        services.AddHostedService<FleetStartupService>(); // must run before the sync loop
        services.AddHostedService<TelemetrySyncService>();

        services.Configure<RentalSettings>(configuration.GetSection(RentalSettings.SectionName));
        services.AddHostedService<ReservationExpiryService>();

        return services;
    }
}
