using Carsharing.Application.Features.Rentals;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>
/// The customer's rentals. A rental moves through:
/// reserve → inspection (doors unlock) → drive ⇄ park → finish, or cancel before driving.
/// </summary>
[ApiController]
[Authorize]
[Route("api/rentals")]
public class RentalsController(ISender sender) : ControllerBase
{
    public record ReserveRequest(Guid CarId);

    public record LocationRequest(double? Latitude, double? Longitude);

    /// <summary>Book a car. It is held free of charge for the reservation time.</summary>
    [HttpPost]
    public Task<RentalDto> Reserve(ReserveRequest body, CancellationToken ct) =>
        sender.Send(new ReserveCarCommand(body.CarId), ct);

    /// <summary>The current rental, or 204 No Content if there is none.</summary>
    [HttpGet("active")]
    [ProducesResponseType<RentalDto>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> GetActive(CancellationToken ct) =>
        await sender.Send(new GetActiveRentalQuery(), ct) is { } rental ? Ok(rental) : NoContent();

    [HttpGet]
    public Task<List<RentalDto>> GetMine(CancellationToken ct) => sender.Send(new GetMyRentalsQuery(), ct);

    [HttpGet("{id:guid}")]
    public Task<RentalDto> Get(Guid id, CancellationToken ct) => sender.Send(new GetRentalQuery(id), ct);

    /// <summary>Unlock the doors and start the inspection. Send the phone's location.</summary>
    [HttpPost("{id:guid}/inspection")]
    public Task<RentalDto> StartInspection(Guid id, LocationRequest? body, CancellationToken ct) =>
        sender.Send(new StartInspectionCommand(id, body?.Latitude, body?.Longitude), ct);

    /// <summary>Start the trip after the inspection, or continue it after parking.</summary>
    [HttpPost("{id:guid}/drive")]
    public Task<RentalDto> Drive(Guid id, CancellationToken ct) => sender.Send(new DriveCommand(id), ct);

    /// <summary>Pause: engine off, doors locked, billed at the parking rate.</summary>
    [HttpPost("{id:guid}/park")]
    public Task<RentalDto> Park(Guid id, CancellationToken ct) => sender.Send(new ParkCommand(id), ct);

    /// <summary>End the trip. Only inside the operating zone and outside no-parking zones.</summary>
    [HttpPost("{id:guid}/finish")]
    public Task<RentalDto> Finish(Guid id, CancellationToken ct) => sender.Send(new FinishRentalCommand(id), ct);

    /// <summary>Cancel before driving (e.g. the car is damaged or dirty).</summary>
    [HttpPost("{id:guid}/cancel")]
    public Task<RentalDto> Cancel(Guid id, CancellationToken ct) => sender.Send(new CancelRentalCommand(id), ct);
}
