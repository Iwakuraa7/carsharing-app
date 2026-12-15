using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Carsharing.Api.Common;

public class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid Id =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var id)
            ? id
            : throw new UnauthorizedException("You are not signed in.");
}
