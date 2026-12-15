using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Auth.Logout;

/// <summary>Revokes a refresh token. Succeeds even if the token is unknown, so logout never fails.</summary>
public record LogoutCommand(string RefreshToken) : IRequest;

public class LogoutHandler(IApplicationDbContext db, TimeProvider clock) : IRequestHandler<LogoutCommand>
{
    public async Task Handle(LogoutCommand request, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(request.RefreshToken)) return;

        var hash = Hashing.Sha256(request.RefreshToken);
        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null || token.RevokedAt is not null) return;

        token.RevokedAt = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(ct);
    }
}
