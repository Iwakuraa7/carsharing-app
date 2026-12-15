using Carsharing.Application.Abstractions;
using Carsharing.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/cars")]
public class CarsController(ICarGateway carGateway) : ControllerBase
{
    /// <summary>Temporary endpoint to poke the car simulator until rentals are implemented.</summary>
    [HttpGet("{telematicsId}/telemetry")]
    public async Task<ActionResult<CarTelemetry>> GetTelemetry(string telematicsId, CancellationToken ct)
    {
        var telemetry = await carGateway.GetTelemetryAsync(telematicsId, ct);
        return telemetry is null ? NotFound() : Ok(telemetry);
    }

    [HttpPost("{telematicsId}/commands/{command}")]
    public async Task<ActionResult<CarCommandResult>> SendCommand(string telematicsId, CarCommand command, CancellationToken ct)
    {
        var result = await carGateway.SendCommandAsync(telematicsId, command, ct);
        return result.Success ? Ok(result) : Conflict(result);
    }
}
