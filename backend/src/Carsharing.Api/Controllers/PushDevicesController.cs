using Carsharing.Application.Features.Notifications;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>Phones that receive the signed-in user's push notifications.</summary>
[ApiController]
[Authorize]
[Route("api/me/push-devices")]
public class PushDevicesController(ISender mediator) : ControllerBase
{
    /// <summary>Registers (or refreshes) this phone's Expo push token. Call it on every launch.</summary>
    [HttpPost]
    public async Task<IActionResult> Register(RegisterPushDeviceCommand command, CancellationToken ct)
    {
        await mediator.Send(command, ct);
        return NoContent();
    }

    /// <summary>Stops notifications to this phone; call it before signing out.</summary>
    [HttpPost("remove")]
    public async Task<IActionResult> Remove(UnregisterPushDeviceCommand command, CancellationToken ct)
    {
        await mediator.Send(command, ct);
        return NoContent();
    }
}
