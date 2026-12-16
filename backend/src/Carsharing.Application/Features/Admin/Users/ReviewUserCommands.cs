using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Notifications;
using Carsharing.Application.Features.Profile;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Users;

public record ApproveUserCommand(Guid UserId) : IRequest<UserDto>;

public class ApproveUserHandler(IApplicationDbContext db, TimeProvider clock, IPushNotifications push)
    : IRequestHandler<ApproveUserCommand, UserDto>
{
    public async Task<UserDto> Handle(ApproveUserCommand request, CancellationToken ct)
    {
        var user = await LoadAsync(db, request.UserId, ct);
        user.Approve(clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        push.Enqueue(user.Id, Notices.AccountApproved());
        return UserDto.From(user);
    }

    internal static async Task<User> LoadAsync(IApplicationDbContext db, Guid id, CancellationToken ct) =>
        await db.Users.Include(u => u.Documents).FirstOrDefaultAsync(u => u.Id == id, ct)
        ?? throw new NotFoundException("User not found.");
}

/// <param name="Reason">Shown to the customer, so say what to fix ("Licence photo is blurry").</param>
public record RejectUserCommand(Guid UserId, string Reason) : IRequest<UserDto>;

public class RejectUserCommandValidator : AbstractValidator<RejectUserCommand>
{
    public RejectUserCommandValidator() => RuleFor(x => x.Reason).NotEmpty().MaximumLength(500);
}

public class RejectUserHandler(IApplicationDbContext db, TimeProvider clock, IPushNotifications push)
    : IRequestHandler<RejectUserCommand, UserDto>
{
    public async Task<UserDto> Handle(RejectUserCommand request, CancellationToken ct)
    {
        var user = await ApproveUserHandler.LoadAsync(db, request.UserId, ct);
        user.Reject(request.Reason, clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        push.Enqueue(user.Id, Notices.AccountRejected(request.Reason.Trim()));
        return UserDto.From(user);
    }
}
