using Carsharing.Application.Abstractions;
using FluentValidation;
using MediatR;

namespace Carsharing.Application.Features.Profile.UpdateProfile;

public record UpdateProfileCommand(string FullName, DateOnly DateOfBirth) : IRequest<UserDto>;

public class UpdateProfileCommandValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileCommandValidator(TimeProvider clock)
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(150)
            .Must(n => n.Trim().Contains(' ')).WithMessage("Enter your first and last name as in your ID.");

        RuleFor(x => x.DateOfBirth)
            .Must(d => d > new DateOnly(1900, 1, 1) && d < DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))
            .WithMessage("Enter a valid date of birth.");
    }
}

public class UpdateProfileHandler(IApplicationDbContext db, ICurrentUser currentUser)
    : IRequestHandler<UpdateProfileCommand, UserDto>
{
    public async Task<UserDto> Handle(UpdateProfileCommand request, CancellationToken ct)
    {
        var user = await db.LoadUserAsync(currentUser.Id, ct);
        user.UpdateProfile(request.FullName, request.DateOfBirth);
        await db.SaveChangesAsync(ct);
        return UserDto.From(user);
    }
}
