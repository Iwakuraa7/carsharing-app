using Carsharing.Application.Abstractions;
using Carsharing.Application.Common;
using Carsharing.Application.Common.Exceptions;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Auth.RefreshSession;

/// <summary>Exchanges a refresh token for a new access + refresh token pair (rotation).</summary>
public record RefreshSessionCommand(string RefreshToken) : IRequest<AuthResponse>;

public class RefreshSessionCommandValidator : AbstractValidator<RefreshSessionCommand>
{
    public RefreshSessionCommandValidator() => RuleFor(x => x.RefreshToken).NotEmpty();
}

public class RefreshSessionHandler(
    IApplicationDbContext db,
    AuthSessionIssuer sessions,
    TimeProvider clock) : IRequestHandler<RefreshSessionCommand, AuthResponse>
{
    public async Task<AuthResponse> Handle(RefreshSessionCommand request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var hash = Hashing.Sha256(request.RefreshToken);

        var token = await db.RefreshTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct)
            ?? throw new UnauthorizedException("Session not found. Please sign in again.");

        if (token.RevokedAt is not null)
        {
            // An already-used token came back: it may have been stolen. End every session of this user.
            var active = await db.RefreshTokens
                .Where(t => t.UserId == token.UserId && t.RevokedAt == null)
                .ToListAsync(ct);
            foreach (var t in active) t.RevokedAt = now;
            await db.SaveChangesAsync(ct);

            throw new UnauthorizedException("Session is no longer valid. Please sign in again.");
        }

        if (!token.IsActive(now))
            throw new UnauthorizedException("Session expired. Please sign in again.");

        var user = await db.Users.Include(u => u.Documents).FirstOrDefaultAsync(u => u.Id == token.UserId, ct)
            ?? throw new UnauthorizedException("Account not found.");

        token.RevokedAt = now;
        var response = sessions.Issue(user);
        await db.SaveChangesAsync(ct);
        return response;
    }
}
