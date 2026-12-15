using Carsharing.Application.Abstractions;
using MediatR;

namespace Carsharing.Application.Features.Profile.SubmitVerification;

/// <summary>Sends the profile and documents to an operator for review.</summary>
public record SubmitVerificationCommand : IRequest<UserDto>;

public class SubmitVerificationHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<SubmitVerificationCommand, UserDto>
{
    public async Task<UserDto> Handle(SubmitVerificationCommand request, CancellationToken ct)
    {
        var user = await db.LoadUserAsync(currentUser.Id, ct);
        user.SubmitForVerification(clock.GetUtcNow().UtcDateTime);
        await db.SaveChangesAsync(ct);
        return UserDto.From(user);
    }
}
