using System.Reflection;
using Carsharing.Application.Common.Behaviors;
using Carsharing.Application.Features.Auth;
using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Live;
using Carsharing.Application.Features.Rentals;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace Carsharing.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(assembly));
        services.AddValidatorsFromAssembly(assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<AuthSessionIssuer>();
        services.AddScoped<RentalOperations>();
        services.AddScoped<BillingService>();
        services.AddScoped<LiveUpdatesInterceptor>();

        return services;
    }
}
