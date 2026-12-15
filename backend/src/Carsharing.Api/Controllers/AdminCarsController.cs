using Carsharing.Application.Abstractions;
using Carsharing.Application.Features.Admin.Fleet;
using Carsharing.Domain.Cars;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/cars")]
public class AdminCarsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public Task<List<AdminCarDto>> GetFleet([FromQuery] CarStatus? status, CancellationToken ct) =>
        sender.Send(new GetFleetQuery(status), ct);

    [HttpGet("{id:guid}")]
    public Task<AdminCarDto> Get(Guid id, CancellationToken ct) => sender.Send(new GetFleetCarQuery(id), ct);

    public record ServiceModeRequest(bool InService);

    [HttpPut("{id:guid}/service")]
    public Task<AdminCarDto> SetServiceMode(Guid id, ServiceModeRequest body, CancellationToken ct) =>
        sender.Send(new SetServiceModeCommand(id, body.InService), ct);

    /// <summary>Unlock, Lock, EnableEngine or DisableEngine.</summary>
    [HttpPost("{id:guid}/commands/{command}")]
    public Task<AdminCarDto> SendCommand(Guid id, CarCommand command, CancellationToken ct) =>
        sender.Send(new SendCarCommand(id, command), ct);
}
