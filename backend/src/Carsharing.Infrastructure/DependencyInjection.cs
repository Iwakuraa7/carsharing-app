using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Live;
using Carsharing.Infrastructure.Auth;
using Carsharing.Infrastructure.Fleet;
using Carsharing.Infrastructure.Notifications;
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
        // The interceptor turns saved changes into live (SignalR) events; see LiveUpdatesInterceptor.
        services.AddDbContext<AppDbContext>((sp, options) => options
            .UseNpgsql(
                configuration.GetConnectionString("Default"),
                npgsql => npgsql.UseNetTopologySuite())
            .AddInterceptors(sp.GetRequiredService<LiveUpdatesInterceptor>()));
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

        // Push notifications: handlers queue them, a background service sends them through Expo.
        services.Configure<PushSettings>(configuration.GetSection(PushSettings.SectionName));
        services.AddSingleton<PushQueue>();
        services.AddSingleton<IPushNotifications>(sp => sp.GetRequiredService<PushQueue>());
        if (string.Equals(configuration[$"{PushSettings.SectionName}:Provider"], "Log", StringComparison.OrdinalIgnoreCase))
            services.AddSingleton<IPushGateway, LoggingPushGateway>();
        else
            services.AddHttpClient<IPushGateway, ExpoPushGateway>(c => c.Timeout = TimeSpan.FromSeconds(15));
        services.AddHostedService<PushDispatchService>();

        services.Configure<RentalSettings>(configuration.GetSection(RentalSettings.SectionName));
        services.AddHostedService<ReservationExpiryService>();

        return services;
    }
}
