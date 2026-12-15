using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Settings;
using Carsharing.Domain.Users;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Carsharing.Infrastructure.Auth;

public class JwtTokenService(IOptions<JwtSettings> options, TimeProvider clock) : ITokenService
{
    public const string RoleClaim = "role";
    public const string PhoneClaim = "phone";

    private readonly JwtSettings _settings = options.Value;
    private readonly JsonWebTokenHandler _handler = new();

    public AccessToken CreateAccessToken(User user)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var expiresAt = now.AddMinutes(_settings.AccessTokenMinutes);

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _settings.Issuer,
            Audience = _settings.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = expiresAt,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim(PhoneClaim, user.PhoneNumber),
                new Claim(RoleClaim, user.Role.ToString())
            ]),
            SigningCredentials = new SigningCredentials(CreateSigningKey(_settings.SigningKey), SecurityAlgorithms.HmacSha256)
        });

        return new AccessToken(token, expiresAt);
    }

    public string CreateRefreshToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));

    public static SymmetricSecurityKey CreateSigningKey(string key) => new(Encoding.UTF8.GetBytes(key));
}
