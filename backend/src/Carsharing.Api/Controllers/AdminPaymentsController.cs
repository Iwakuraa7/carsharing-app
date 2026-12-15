using Carsharing.Application.Features.Admin.Payments;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>Every call to the payment provider (holds, captures, charges, refunds), newest first.</summary>
[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/payments")]
public class AdminPaymentsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AdminPaymentDto>> Get(
        [FromQuery] Guid? rentalId = null,
        [FromQuery] bool failedOnly = false,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        CancellationToken ct = default) =>
        sender.Send(new GetPaymentsQuery(rentalId, failedOnly, page, pageSize), ct);
}
