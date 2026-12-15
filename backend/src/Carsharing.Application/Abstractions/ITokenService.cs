using Carsharing.Domain.Users;

namespace Carsharing.Application.Abstractions;

public interface ITokenService
{
    AccessToken CreateAccessToken(User user);

    /// <summary>A new random refresh token. Store only its hash (see <c>Hashing.Sha256</c>).</summary>
    string CreateRefreshToken();
}

public record AccessToken(string Token, DateTime ExpiresAt);
