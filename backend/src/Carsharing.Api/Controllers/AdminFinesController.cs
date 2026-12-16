using Carsharing.Application.Features.Admin.Fines;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Domain.Fines;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>Fines: issue (charged to the customer's card at once), charge again, cancel (refunds a paid one).</summary>
[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/fines")]
public class AdminFinesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AdminFineDto>> List([FromQuery] FineStatus? status, [FromQuery] Guid? userId,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 25, CancellationToken ct = default) =>
        sender.Send(new GetFinesQuery(status, userId, page, pageSize), ct);

    public record IssueRequest(Guid UserId, FineType Type, long AmountTyiyn, string Description, Guid? RentalId, Guid? DamageReportId);

    [HttpPost]
    public Task<AdminFineDto> Issue(IssueRequest body, CancellationToken ct) =>
        sender.Send(new IssueFineCommand(body.UserId, body.Type, body.AmountTyiyn, body.Description, body.RentalId,
            body.DamageReportId), ct);

    [HttpPost("{id:guid}/charge")]
    public Task<AdminFineDto> Charge(Guid id, CancellationToken ct) => sender.Send(new ChargeFineCommand(id), ct);

    public record CancelRequest(string Reason);

    [HttpPost("{id:guid}/cancel")]
    public Task<AdminFineDto> Cancel(Guid id, CancelRequest body, CancellationToken ct) =>
        sender.Send(new CancelFineCommand(id, body.Reason), ct);
}
