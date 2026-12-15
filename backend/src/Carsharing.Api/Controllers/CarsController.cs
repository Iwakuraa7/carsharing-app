using Carsharing.Application.Features.Cars;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

[ApiController]
[Authorize]
[Route("api")]
public class CarsController(ISender sender) : ControllerBase
{
    /// <summary>Available cars near a point, nearest first.</summary>
    [HttpGet("cars")]
    public Task<List<CarDto>> GetNearby(
        [FromQuery] double lat, [FromQuery] double lng, [FromQuery] int radius = 5_000, CancellationToken ct = default) =>
        sender.Send(new GetNearbyCarsQuery(lat, lng, radius), ct);

    [HttpGet("cars/{id:guid}")]
    public Task<CarDto> Get(Guid id, CancellationToken ct) => sender.Send(new GetCarQuery(id), ct);

    /// <summary>Operating area and no-parking zones, for drawing on the map.</summary>
    [HttpGet("zones")]
    public Task<List<ZoneDto>> GetZones(CancellationToken ct) => sender.Send(new GetZonesQuery(), ct);
}
