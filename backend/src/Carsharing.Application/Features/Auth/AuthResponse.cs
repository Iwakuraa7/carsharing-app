using Carsharing.Application.Features.Profile;

namespace Carsharing.Application.Features.Auth;

public record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt,
    UserDto User);
