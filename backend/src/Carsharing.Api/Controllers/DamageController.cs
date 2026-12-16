using Carsharing.Application.Features.Damage;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/damage")]
public class DamageController(ISender sender) : ControllerBase
{
    /// <summary>
    /// A photo of a damage report: operators see all, customers their own reports' photos and those of open
    /// damage on the car they are renting.
    /// </summary>
    [HttpGet("{reportId:guid}/photos/{photoId:guid}")]
    public async Task<IActionResult> Photo(Guid reportId, Guid photoId, CancellationToken ct)
    {
        var photo = await sender.Send(new GetDamagePhotoQuery(reportId, photoId), ct);
        Response.Headers.CacheControl = "private, max-age=3600"; // photos never change
        return File(photo.Content, photo.ContentType);
    }
}
