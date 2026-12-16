using Carsharing.Application.Features.Damage;
using Carsharing.Application.Features.Profile.UploadDocument;
using Carsharing.Application.Features.Rentals;
using Carsharing.Domain.Damage;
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

    /// <summary>The customer's rentals, newest first (trip history).</summary>
    [HttpGet]
    public Task<List<RentalDto>> GetMine([FromQuery] int page = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        sender.Send(new GetMyRentalsQuery(page, pageSize), ct);

    /// <summary>The receipt of a trip: price, steps, payments, damage reported and fines.</summary>
    [HttpGet("{id:guid}/receipt")]
    public Task<TripReceiptDto> Receipt(Guid id, CancellationToken ct) => sender.Send(new GetTripReceiptQuery(id), ct);

    /// <summary>Damage already known on the rental's car, so it isn't reported twice.</summary>
    [HttpGet("{id:guid}/damage")]
    public Task<List<KnownDamageDto>> KnownDamage(Guid id, CancellationToken ct) => sender.Send(new GetCarDamageQuery(id), ct);

    /// <summary>
    /// Report damage or dirt with 1-6 photos (multipart: <c>area</c>, <c>description</c>, <c>photos</c>).
    /// During the inspection it shows the damage was there before the trip.
    /// </summary>
    [HttpPost("{id:guid}/damage")]
    [RequestSizeLimit(DamageReport.MaxPhotos * UploadDocumentCommandValidator.MaxBytes + 1024 * 1024)]
    public async Task<DamageReportDto> ReportDamage(Guid id, [FromForm] DamageArea area, [FromForm] string? description,
        [FromForm] List<IFormFile> photos, CancellationToken ct)
    {
        var streams = new List<Stream>();
        try
        {
            var uploads = photos.Select(f =>
            {
                var stream = f.OpenReadStream();
                streams.Add(stream);
                return new UploadedPhoto(stream, f.Length, f.ContentType ?? "");
            }).ToList();
            return await sender.Send(new ReportDamageCommand(id, area, description ?? "", uploads), ct);
        }
        finally
        {
            foreach (var stream in streams) await stream.DisposeAsync();
        }
    }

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
