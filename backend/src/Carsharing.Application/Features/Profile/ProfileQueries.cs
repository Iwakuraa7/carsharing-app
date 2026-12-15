using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Profile;

public record GetMeQuery : IRequest<UserDto>;

public class GetMeHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<GetMeQuery, UserDto>
{
    public async Task<UserDto> Handle(GetMeQuery request, CancellationToken ct) =>
        UserDto.From(await db.LoadUserAsync(currentUser.Id, ct));
}

internal static class UserLoading
{
    public static async Task<User> LoadUserAsync(this IApplicationDbContext db, Guid userId, CancellationToken ct) =>
        await db.Users.Include(u => u.Documents).FirstOrDefaultAsync(u => u.Id == userId, ct)
        ?? throw new NotFoundException("User not found.");
}
