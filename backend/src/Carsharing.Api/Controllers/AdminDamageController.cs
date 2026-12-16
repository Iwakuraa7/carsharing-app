using Carsharing.Application.Features.Admin.Damage;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Domain.Damage;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>Damage reports from customers: review them and find who caused the damage. Photos: api/damage/{id}/photos/{photoId}.</summary>
[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/damage")]
public class AdminDamageController(ISender sender) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AdminDamageListItem>> List([FromQuery] DamageStatus? status, [FromQuery] Guid? carId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) =>
        sender.Send(new GetDamageReportsQuery(status, carId, page, pageSize), ct);

    [HttpGet("{id:guid}")]
    public Task<AdminDamageDetailDto> Get(Guid id, CancellationToken ct) => sender.Send(new GetDamageReportQuery(id), ct);

    public record ReviewRequest(DamageStatus Status, string? Note);

    [HttpPost("{id:guid}/review")]
    public Task<AdminDamageDetailDto> Review(Guid id, ReviewRequest body, CancellationToken ct) =>
        sender.Send(new ReviewDamageCommand(id, body.Status, body.Note), ct);
}
