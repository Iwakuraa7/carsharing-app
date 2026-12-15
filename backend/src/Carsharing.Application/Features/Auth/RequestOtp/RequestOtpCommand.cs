using System.Security.Cryptography;
using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Common.Settings;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Carsharing.Application.Features.Auth.RequestOtp;

public record RequestOtpCommand(string PhoneNumber) : IRequest<RequestOtpResponse>;

/// <param name="DevCode">Only filled when <see cref="OtpSettings.ExposeCodeInResponse"/> is on (development).</param>
public record RequestOtpResponse(string PhoneNumber, DateTime ExpiresAt, DateTime ResendAvailableAt, string? DevCode);

public class RequestOtpCommandValidator : AbstractValidator<RequestOtpCommand>
{
    public RequestOtpCommandValidator()
    {
        RuleFor(x => x.PhoneNumber)
            .Must(p => PhoneNumber.TryNormalize(p, out _))
            .WithMessage("Enter a valid Kyrgyz phone number, e.g. +996 555 123 456.");
    }
}

public class RequestOtpHandler(
    IApplicationDbContext db,
    ISmsSender sms,
    IOptions<OtpSettings> options,
    TimeProvider clock) : IRequestHandler<RequestOtpCommand, RequestOtpResponse>
{
    public async Task<RequestOtpResponse> Handle(RequestOtpCommand request, CancellationToken ct)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow().UtcDateTime;
        PhoneNumber.TryNormalize(request.PhoneNumber, out var phone);

        var activeCodes = await db.OtpCodes
            .Where(c => c.PhoneNumber == phone && c.ConsumedAt == null)
            .ToListAsync(ct);

        var latest = activeCodes.MaxBy(c => c.CreatedAt);
        if (latest is not null)
        {
            var resendAt = latest.CreatedAt.AddSeconds(settings.ResendCooldownSeconds);
            if (now < resendAt)
                throw new TooManyRequestsException("Please wait before requesting another code.", resendAt - now);
        }

        // Only the newest code is valid.
        foreach (var old in activeCodes) old.ConsumedAt = now;

        var code = GenerateCode(settings.CodeLength);
        var otp = new OtpCode
        {
            Id = Guid.NewGuid(),
            PhoneNumber = phone!,
            CodeHash = HashCode(phone!, code),
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(settings.LifetimeMinutes)
        };
        db.OtpCodes.Add(otp);
        await db.SaveChangesAsync(ct);

        await sms.SendAsync(phone!, $"Your carsharing code: {code}", ct);

        return new RequestOtpResponse(
            phone!,
            otp.ExpiresAt,
            now.AddSeconds(settings.ResendCooldownSeconds),
            settings.ExposeCodeInResponse ? code : null);
    }

    internal static string HashCode(string phone, string code) => Hashing.Sha256($"{phone}:{code}");

    private static string GenerateCode(int length) =>
        RandomNumberGenerator.GetInt32(0, (int)Math.Pow(10, length)).ToString().PadLeft(length, '0');
}
