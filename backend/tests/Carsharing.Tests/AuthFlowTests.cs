using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Auth;
using Carsharing.Application.Features.Auth.RefreshSession;
using Carsharing.Application.Features.Auth.RequestOtp;
using Carsharing.Application.Features.Auth.VerifyOtp;
using Carsharing.Domain.Users;
using Carsharing.Infrastructure.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Carsharing.Tests;

public class AuthFlowTests
{
    private const string Phone = "+996555123456";
    private const string AdminPhone = "+996700000001";

    private readonly TestDbContext _db = TestDbContext.Create();
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly RecordingSms _sms = new();

    private readonly OtpSettings _otp = new()
    {
        CodeLength = 6, LifetimeMinutes = 5, MaxAttempts = 3, ResendCooldownSeconds = 60, ExposeCodeInResponse = true
    };

    private readonly JwtSettings _jwt = new() { SigningKey = new string('k', 40), RefreshTokenDays = 30 };

    private RequestOtpHandler RequestHandler() => new(_db, _sms, Options.Create(_otp), _clock);

    private AuthSessionIssuer Issuer() =>
        new(_db, new JwtTokenService(Options.Create(_jwt), _clock), Options.Create(_jwt), _clock);

    private VerifyOtpHandler VerifyHandler() =>
        new(_db, Issuer(), Options.Create(_otp), Options.Create(new AdminSettings { PhoneNumbers = [AdminPhone] }), _clock);

    private RefreshSessionHandler RefreshHandler() => new(_db, Issuer(), _clock);

    private async Task<string> RequestCode(string phone = Phone)
    {
        var response = await RequestHandler().Handle(new RequestOtpCommand(phone), default);
        return response.DevCode!;
    }

    [Fact]
    public async Task First_sign_in_creates_a_customer_and_returns_tokens()
    {
        var code = await RequestCode("0555 123 456");

        var auth = await VerifyHandler().Handle(new VerifyOtpCommand("0555 123 456", code), default);

        Assert.False(string.IsNullOrEmpty(auth.AccessToken));
        Assert.False(string.IsNullOrEmpty(auth.RefreshToken));
        Assert.Equal(Phone, auth.User.PhoneNumber);
        Assert.Equal(UserRole.Customer, auth.User.Role);
        Assert.Equal(VerificationStatus.NotSubmitted, auth.User.VerificationStatus);
        Assert.Contains(code, _sms.Messages.Single());

        var stored = await _db.RefreshTokens.SingleAsync();
        Assert.NotEqual(auth.RefreshToken, stored.TokenHash); // only the hash is stored
    }

    [Fact]
    public async Task Signing_in_again_reuses_the_same_account()
    {
        var first = await VerifyHandler().Handle(new VerifyOtpCommand(Phone, await RequestCode()), default);
        _clock.Advance(TimeSpan.FromMinutes(2));
        var second = await VerifyHandler().Handle(new VerifyOtpCommand(Phone, await RequestCode()), default);

        Assert.Equal(first.User.Id, second.User.Id);
        Assert.Equal(1, await _db.Users.CountAsync());
    }

    [Fact]
    public async Task Configured_admin_phone_gets_admin_role()
    {
        var auth = await VerifyHandler().Handle(new VerifyOtpCommand(AdminPhone, await RequestCode(AdminPhone)), default);

        Assert.Equal(UserRole.Admin, auth.User.Role);
    }

    [Fact]
    public async Task Wrong_codes_are_limited_then_even_the_right_code_fails()
    {
        var code = await RequestCode();
        var wrong = code == "000000" ? "111111" : "000000";

        for (var i = 0; i < _otp.MaxAttempts; i++)
            await Assert.ThrowsAsync<UnauthorizedException>(() =>
                VerifyHandler().Handle(new VerifyOtpCommand(Phone, wrong), default));

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            VerifyHandler().Handle(new VerifyOtpCommand(Phone, code), default));
    }

    [Fact]
    public async Task Expired_code_is_rejected()
    {
        var code = await RequestCode();
        _clock.Advance(TimeSpan.FromMinutes(_otp.LifetimeMinutes + 1));

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            VerifyHandler().Handle(new VerifyOtpCommand(Phone, code), default));
    }

    [Fact]
    public async Task New_code_cannot_be_requested_during_cooldown_and_replaces_the_old_one()
    {
        var oldCode = await RequestCode();

        await Assert.ThrowsAsync<TooManyRequestsException>(() => RequestCode());

        _clock.Advance(TimeSpan.FromSeconds(_otp.ResendCooldownSeconds));
        var newCode = await RequestCode();

        if (oldCode != newCode)
            await Assert.ThrowsAsync<UnauthorizedException>(() =>
                VerifyHandler().Handle(new VerifyOtpCommand(Phone, oldCode), default));

        var auth = await VerifyHandler().Handle(new VerifyOtpCommand(Phone, newCode), default);
        Assert.Equal(Phone, auth.User.PhoneNumber);
    }

    [Fact]
    public async Task Refresh_rotates_the_token()
    {
        var auth = await VerifyHandler().Handle(new VerifyOtpCommand(Phone, await RequestCode()), default);

        var refreshed = await RefreshHandler().Handle(new RefreshSessionCommand(auth.RefreshToken), default);

        Assert.NotEqual(auth.RefreshToken, refreshed.RefreshToken);
        Assert.Equal(auth.User.Id, refreshed.User.Id);
    }

    [Fact]
    public async Task Reusing_an_old_refresh_token_ends_every_session()
    {
        var auth = await VerifyHandler().Handle(new VerifyOtpCommand(Phone, await RequestCode()), default);
        var refreshed = await RefreshHandler().Handle(new RefreshSessionCommand(auth.RefreshToken), default);

        // Someone replays the first (already rotated) token...
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            RefreshHandler().Handle(new RefreshSessionCommand(auth.RefreshToken), default));

        // ...so the legitimate newer token stops working too.
        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            RefreshHandler().Handle(new RefreshSessionCommand(refreshed.RefreshToken), default));
    }

    [Fact]
    public async Task Expired_refresh_token_is_rejected()
    {
        var auth = await VerifyHandler().Handle(new VerifyOtpCommand(Phone, await RequestCode()), default);
        _clock.Advance(TimeSpan.FromDays(_jwt.RefreshTokenDays + 1));

        await Assert.ThrowsAsync<UnauthorizedException>(() =>
            RefreshHandler().Handle(new RefreshSessionCommand(auth.RefreshToken), default));
    }

    private class RecordingSms : ISmsSender
    {
        public List<string> Messages { get; } = [];

        public Task SendAsync(string phoneNumber, string message, CancellationToken ct = default)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
