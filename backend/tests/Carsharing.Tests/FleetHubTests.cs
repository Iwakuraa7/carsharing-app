using System.Collections.Concurrent;
using System.Text.Json;
using Carsharing.Api.Common;
using Carsharing.Api.Hubs;
using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Live;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using Carsharing.Domain.Users;
using Carsharing.Infrastructure.Auth;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Carsharing.Tests;

/// <summary>
/// The real hub over a real (in-process) server: JWT from the query string, user and operator groups, and the
/// JSON the apps receive.
/// </summary>
public sealed class FleetHubTests : IAsyncLifetime
{
    private static readonly JwtSettings Jwt = new() { SigningKey = "test-signing-key-0123456789-0123456789-abcdef" };
    private WebApplication _app = null!;

    public async Task InitializeAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddCarsharingJwt(Jwt);
        builder.Services.AddAuthorization();
        builder.Services.AddLiveUpdates();

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        _app.MapHub<FleetHub>("/hubs/fleet");
        await _app.StartAsync();
    }

    public async Task DisposeAsync() => await _app.DisposeAsync();

    private ILiveUpdates Live => _app.Services.GetRequiredService<ILiveUpdates>();

    private static string TokenFor(Guid userId, UserRole role) =>
        new JwtTokenService(Options.Create(Jwt), TimeProvider.System)
            .CreateAccessToken(new User { Id = userId, PhoneNumber = "+996555000000", Role = role }).Token;

    /// <summary>A connected client that writes down every event it receives.</summary>
    private async Task<(HubConnection Hub, ConcurrentQueue<(string Event, JsonElement Payload)> Inbox)> Connect(string? token)
    {
        var server = _app.GetTestServer();
        var hub = new HubConnectionBuilder()
            .WithUrl(new Uri(server.BaseAddress, "hubs/fleet"), o =>
            {
                o.Transports = HttpTransportType.LongPolling; // the test server has no real sockets
                o.HttpMessageHandlerFactory = _ => server.CreateHandler();
                if (token is not null) o.AccessTokenProvider = () => Task.FromResult<string?>(token);
            })
            .Build();

        var inbox = new ConcurrentQueue<(string, JsonElement)>();
        foreach (var name in new[] { LiveEvents.RentalChanged, LiveEvents.CarStatusChanged, LiveEvents.AccountChanged })
            hub.On<JsonElement>(name, payload => inbox.Enqueue((name, payload)));

        await hub.StartAsync();
        return (hub, inbox);
    }

    private static async Task WaitFor(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) await Task.Delay(20);
        Assert.True(condition(), "The expected event never arrived.");
    }

    [Fact]
    public async Task Events_reach_exactly_the_right_people()
    {
        var customer = Guid.NewGuid();
        var otherCustomer = Guid.NewGuid();
        var (c1, mine) = await Connect(TokenFor(customer, UserRole.Customer));
        var (c2, theirs) = await Connect(TokenFor(otherCustomer, UserRole.Customer));
        var (c3, operators) = await Connect(TokenFor(Guid.NewGuid(), UserRole.Admin));

        var rental = new RentalChanged(Guid.NewGuid(), customer, Guid.NewGuid(), RentalStatus.Driving, PaymentStatus.Held);
        await Live.ToUserAsync(customer, LiveEvents.RentalChanged, rental);
        await Live.ToOperatorsAsync(LiveEvents.AccountChanged, new AccountChanged(otherCustomer, VerificationStatus.Approved));
        await Live.ToEveryoneAsync(LiveEvents.CarStatusChanged, new CarStatusChanged(rental.CarId, Domain.Cars.CarStatus.InRental));

        await WaitFor(() => mine.Count == 2 && theirs.Count == 1 && operators.Count == 2);
        await Task.Delay(100); // nothing else trickles in

        // Same JSON as the REST API: camelCase, enums as strings.
        var received = mine.Single(m => m.Event == LiveEvents.RentalChanged).Payload;
        Assert.Equal(rental.RentalId.ToString(), received.GetProperty("rentalId").GetString());
        Assert.Equal("Driving", received.GetProperty("status").GetString());
        Assert.Equal("Held", received.GetProperty("paymentStatus").GetString());

        Assert.DoesNotContain(theirs, m => m.Event == LiveEvents.RentalChanged);
        Assert.DoesNotContain(operators, m => m.Event == LiveEvents.RentalChanged);
        Assert.Equal("Approved", operators.Single(m => m.Event == LiveEvents.AccountChanged).Payload
            .GetProperty("verificationStatus").GetString());
        Assert.Equal(LiveEvents.CarStatusChanged, Assert.Single(theirs).Event);

        await Task.WhenAll(c1.DisposeAsync().AsTask(), c2.DisposeAsync().AsTask(), c3.DisposeAsync().AsTask());
    }

    [Fact]
    public async Task Anonymous_and_forged_connections_are_refused()
    {
        await Assert.ThrowsAnyAsync<Exception>(() => Connect(null));

        var forged = new JwtTokenService(
                Options.Create(new JwtSettings { SigningKey = "someone-elses-key-0123456789-0123456789-xyz" }), TimeProvider.System)
            .CreateAccessToken(new User { Id = Guid.NewGuid(), PhoneNumber = "+996555000000", Role = UserRole.Admin }).Token;
        await Assert.ThrowsAnyAsync<Exception>(() => Connect(forged));
    }
}
