using Carsharing.Application.Features.Admin.Rentals;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/rentals")]
public class AdminRentalsController(ISender sender) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AdminRentalDto>> Get(
        [FromQuery] RentalFilter filter = RentalFilter.Active,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default) =>
        sender.Send(new GetRentalsQuery(filter, page, pageSize), ct);

    /// <summary>End a rental on the customer's behalf (no zone check). The car is locked and immobilised.</summary>
    [HttpPost("{id:guid}/end")]
    public Task<AdminRentalDto> End(Guid id, CancellationToken ct) =>
        sender.Send(new EndRentalByOperatorCommand(id), ct);
}
