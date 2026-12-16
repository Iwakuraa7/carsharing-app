using Carsharing.Application.Abstractions;
using Carsharing.Application.Features.Notifications;
using Carsharing.Domain.Notifications;
using Carsharing.Infrastructure.Notifications;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Carsharing.Tests;

/// <summary>Registering phones for push notifications and sending to them.</summary>
public class PushDeviceTests
{
    private const string Token = "ExponentPushToken[abcdefghijklmnop]";
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly Guid _alice = Guid.NewGuid();
    private readonly Guid _bob = Guid.NewGuid();

    private TestDbContext NewDb() => TestDbContext.Create(_dbName);

    private async Task Register(Guid userId, string token = Token, string platform = "android")
    {
        await using var db = NewDb();
        await new RegisterPushDeviceHandler(db, new User(userId), _clock).Handle(new(token, platform), default);
    }

    private List<PushDevice> Devices()
    {
        using var db = NewDb();
        return db.PushDevices.ToList();
    }

    [Fact]
    public async Task Registering_twice_keeps_one_row_and_a_new_user_takes_the_phone_over()
    {
        await Register(_alice);
        _clock.Advance(TimeSpan.FromHours(1));
        await Register(_alice);
        var device = Assert.Single(Devices());
        Assert.Equal(_alice, device.UserId);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, device.LastSeenAt);

        await Register(_bob, platform: "ios"); // Bob signs in on Alice's phone
        device = Assert.Single(Devices());
        Assert.Equal((_bob, "ios"), (device.UserId, device.Platform));
    }

    [Fact]
    public async Task Only_the_newest_phones_of_a_user_are_kept()
    {
        for (var i = 0; i < RegisterPushDeviceHandler.MaxDevicesPerUser + 3; i++)
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            await Register(_alice, $"ExponentPushToken[{i:D4}]");
        }
        var tokens = Devices().Select(d => d.Token).ToList();
        Assert.Equal(RegisterPushDeviceHandler.MaxDevicesPerUser, tokens.Count);
        Assert.DoesNotContain("ExponentPushToken[0000]", tokens);
        Assert.Contains("ExponentPushToken[0012]", tokens);
    }

    [Fact]
    public async Task Sign_out_removes_only_your_own_phone()
    {
        await Register(_alice);
        await using (var db = NewDb())
            await new UnregisterPushDeviceHandler(db, new User(_bob)).Handle(new(Token), default);
        Assert.Single(Devices());

        await using (var db = NewDb())
            await new UnregisterPushDeviceHandler(db, new User(_alice)).Handle(new(Token), default);
        Assert.Empty(Devices());
    }

    [Theory]
    [InlineData("not-a-token", "android")]
    [InlineData(Token, "symbian")]
    [InlineData("", "ios")]
    public void Bad_registrations_are_rejected(string token, string platform)
    {
        var result = new RegisterPushDeviceValidator().Validate(new RegisterPushDeviceCommand(token, platform));
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Dispatch_sends_to_every_phone_of_the_user_and_forgets_dead_ones()
    {
        await Register(_alice, "ExponentPushToken[phone]");
        await Register(_alice, "ExponentPushToken[tablet]", "ios");
        await Register(_bob, "ExponentPushToken[bob]");

        var gateway = new FakeGateway { Dead = ["ExponentPushToken[tablet]"] };
        var services = new ServiceCollection().AddScoped<IApplicationDbContext>(_ => NewDb()).BuildServiceProvider();
        var dispatcher = new PushDispatchService(new PushQueue(NullLogger<PushQueue>.Instance), gateway,
            services.GetRequiredService<IServiceScopeFactory>(), NullLogger<PushDispatchService>.Instance);

        await dispatcher.DispatchAsync([(_alice, new PushMessage("Hi", "There"))], default);

        Assert.Equal(["ExponentPushToken[phone]", "ExponentPushToken[tablet]"],
            gateway.Sent.Select(t => t.Token).Order());
        Assert.Equal(["ExponentPushToken[bob]", "ExponentPushToken[phone]"], Devices().Select(d => d.Token).Order());
    }

    private class User(Guid id) : ICurrentUser
    {
        public Guid Id { get; } = id;
    }

    private class FakeGateway : IPushGateway
    {
        public List<PushTicket> Sent { get; } = [];
        public List<string> Dead { get; init; } = [];

        public Task<PushSendResult> SendAsync(IReadOnlyList<PushTicket> tickets, CancellationToken ct)
        {
            Sent.AddRange(tickets);
            return Task.FromResult(new PushSendResult(Dead.Where(d => tickets.Any(t => t.Token == d)).ToList()));
        }
    }
}
