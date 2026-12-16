using Carsharing.Application.Abstractions;
using Carsharing.Domain.Notifications;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Notifications;

/// <summary>The app registers its Expo push token on every launch after sign-in.</summary>
public record RegisterPushDeviceCommand(string Token, string Platform) : IRequest;

public class RegisterPushDeviceValidator : AbstractValidator<RegisterPushDeviceCommand>
{
    public RegisterPushDeviceValidator()
    {
        RuleFor(x => x.Token).NotEmpty().MaximumLength(PushDevice.MaxTokenLength)
            .Must(t => t.StartsWith("ExponentPushToken[") || t.StartsWith("ExpoPushToken["))
            .WithMessage("Not an Expo push token.");
        RuleFor(x => x.Platform).NotEmpty().Must(p => p is "ios" or "android" or "web")
            .WithMessage("Platform must be ios, android or web.");
    }
}

public class RegisterPushDeviceHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<RegisterPushDeviceCommand>
{
    /// <summary>Keeps the table small if a phone keeps getting new tokens (reinstalls).</summary>
    public const int MaxDevicesPerUser = 10;

    public async Task Handle(RegisterPushDeviceCommand request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var now = clock.GetUtcNow().UtcDateTime;

        var device = await db.PushDevices.FirstOrDefaultAsync(d => d.Token == request.Token, ct);
        if (device is null)
        {
            device = new PushDevice { Id = Guid.NewGuid(), Token = request.Token, CreatedAt = now };
            db.PushDevices.Add(device);
        }
        // Someone else signed in on this phone before: their notifications must not come here any more.
        device.UserId = userId;
        device.Platform = request.Platform;
        device.LastSeenAt = now;

        var stale = await db.PushDevices
            .Where(d => d.UserId == userId && d.Token != request.Token)
            .OrderByDescending(d => d.LastSeenAt)
            .Skip(MaxDevicesPerUser - 1)
            .ToListAsync(ct);
        db.PushDevices.RemoveRange(stale);

        await db.SaveChangesAsync(ct);
    }
}

/// <summary>Called on sign-out, so the next person to use the phone doesn't get this user's notifications.</summary>
public record UnregisterPushDeviceCommand(string Token) : IRequest;

public class UnregisterPushDeviceHandler(IApplicationDbContext db, ICurrentUser currentUser)
    : IRequestHandler<UnregisterPushDeviceCommand>
{
    public async Task Handle(UnregisterPushDeviceCommand request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var devices = await db.PushDevices.Where(d => d.Token == request.Token && d.UserId == userId).ToListAsync(ct);
        if (devices.Count == 0) return; // already gone: nothing to do
        db.PushDevices.RemoveRange(devices);
        await db.SaveChangesAsync(ct);
    }
}
