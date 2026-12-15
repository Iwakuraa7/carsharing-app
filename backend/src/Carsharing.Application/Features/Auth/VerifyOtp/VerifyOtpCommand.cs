using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Auth.RequestOtp;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Carsharing.Application.Features.Auth.VerifyOtp;

/// <summary>Checks the SMS code and signs the user in, creating the account on first sign-in.</summary>
public record VerifyOtpCommand(string PhoneNumber, string Code) : IRequest<AuthResponse>;

public class VerifyOtpCommandValidator : AbstractValidator<VerifyOtpCommand>
{
    public VerifyOtpCommandValidator()
    {
        RuleFor(x => x.PhoneNumber)
            .Must(p => PhoneNumber.TryNormalize(p, out _))
            .WithMessage("Enter a valid Kyrgyz phone number.");
        RuleFor(x => x.Code).NotEmpty().Matches("^[0-9]{4,8}$").WithMessage("The code must contain only digits.");
    }
}

public class VerifyOtpHandler(
    IApplicationDbContext db,
    AuthSessionIssuer sessions,
    IOptions<OtpSettings> otpOptions,
    IOptions<AdminSettings> adminOptions,
    TimeProvider clock) : IRequestHandler<VerifyOtpCommand, AuthResponse>
{
    public async Task<AuthResponse> Handle(VerifyOtpCommand request, CancellationToken ct)
    {
        var maxAttempts = otpOptions.Value.MaxAttempts;
        var now = clock.GetUtcNow().UtcDateTime;
        PhoneNumber.TryNormalize(request.PhoneNumber, out var phone);

        var otp = await db.OtpCodes
            .Where(c => c.PhoneNumber == phone && c.ConsumedAt == null)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (otp is null || !otp.IsUsable(now, maxAttempts))
            throw new UnauthorizedException("The code has expired. Request a new one.");

        if (!Hashing.FixedTimeEquals(otp.CodeHash, RequestOtpHandler.HashCode(phone!, request.Code)))
        {
            otp.FailedAttempts++;
            await db.SaveChangesAsync(ct);

            var left = maxAttempts - otp.FailedAttempts;
            throw new UnauthorizedException(left > 0
                ? $"Wrong code. {left} attempt(s) left."
                : "Too many wrong attempts. Request a new code.");
        }

        otp.ConsumedAt = now;

        var user = await db.Users.Include(u => u.Documents).FirstOrDefaultAsync(u => u.PhoneNumber == phone, ct);
        if (user is null)
        {
            user = new User { Id = Guid.NewGuid(), PhoneNumber = phone!, CreatedAt = now };
            db.Users.Add(user);
        }

        if (IsConfiguredAdmin(phone!)) user.Role = UserRole.Admin;

        var response = sessions.Issue(user);
        await db.SaveChangesAsync(ct);
        return response;
    }

    private bool IsConfiguredAdmin(string phone) =>
        adminOptions.Value.PhoneNumbers.Any(p => PhoneNumber.TryNormalize(p, out var admin) && admin == phone);
}
