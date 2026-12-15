using Carsharing.Application.Features.Auth;
using Carsharing.Application.Features.Auth.Logout;
using Carsharing.Application.Features.Auth.RefreshSession;
using Carsharing.Application.Features.Auth.RequestOtp;
using Carsharing.Application.Features.Auth.VerifyOtp;
using MediatR;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Carsharing.Api.Controllers;

/// <summary>Phone-number sign-in: request an SMS code, verify it, then keep the session alive with refresh tokens.</summary>
[ApiController]
[Route("api/auth")]
public class AuthController(ISender mediator) : ControllerBase
{
    [HttpPost("otp/request")]
    [EnableRateLimiting(RateLimitPolicies.Otp)]
    public Task<RequestOtpResponse> RequestOtp(RequestOtpCommand command, CancellationToken ct) =>
        mediator.Send(command, ct);

    [HttpPost("otp/verify")]
    [EnableRateLimiting(RateLimitPolicies.Otp)]
    public Task<AuthResponse> VerifyOtp(VerifyOtpCommand command, CancellationToken ct) =>
        mediator.Send(command, ct);

    [HttpPost("refresh")]
    public Task<AuthResponse> Refresh(RefreshSessionCommand command, CancellationToken ct) =>
        mediator.Send(command, ct);

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(LogoutCommand command, CancellationToken ct)
    {
        await mediator.Send(command, ct);
        return NoContent();
    }
}

public static class RateLimitPolicies
{
    public const string Otp = "otp";
}
