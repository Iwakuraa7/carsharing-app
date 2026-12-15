using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;
using Carsharing.Application.Common.Settings;
using Carsharing.Application.Features.Profile;
using Carsharing.Domain.Users;
using Microsoft.Extensions.Options;

namespace Carsharing.Application.Features.Auth;

/// <summary>Creates an access token plus a stored (hashed) refresh token for a user.</summary>
public class AuthSessionIssuer(
    IApplicationDbContext db,
    ITokenService tokens,
    IOptions<JwtSettings> jwt,
    TimeProvider clock)
{
    /// <summary>Adds the refresh token to the context; the caller saves changes.</summary>
    public AuthResponse Issue(User user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var access = tokens.CreateAccessToken(user);
        var refresh = tokens.CreateRefreshToken();
        var refreshExpiresAt = now.AddDays(jwt.Value.RefreshTokenDays);

        db.RefreshTokens.Add(new RefreshToken
        {
            Id = Guid.NewGuid(),
            UserId = user.Id,
            TokenHash = Hashing.Sha256(refresh),
            CreatedAt = now,
            ExpiresAt = refreshExpiresAt
        });

        return new AuthResponse(access.Token, access.ExpiresAt, refresh, refreshExpiresAt, UserDto.From(user));
    }
}
