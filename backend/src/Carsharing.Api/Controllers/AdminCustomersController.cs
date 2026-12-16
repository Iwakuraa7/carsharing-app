using Carsharing.Application.Features.Admin.Customers;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>Customers: who they are, what they rented and paid, and blocking.</summary>
[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/customers")]
public class AdminCustomersController(ISender sender) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<CustomerListItem>> List(
        [FromQuery] string? search,
        [FromQuery] CustomerFilter filter = CustomerFilter.All,
        [FromQuery] CustomerSort sort = CustomerSort.Newest,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken ct = default) =>
        sender.Send(new GetCustomersQuery(search, filter, sort, page, pageSize), ct);

    [HttpGet("{id:guid}")]
    public Task<CustomerDetailsDto> Get(Guid id, CancellationToken ct) => sender.Send(new GetCustomerQuery(id), ct);

    public record BlockRequest(string Reason);

    /// <summary>Stops the customer from booking (a running rental is left alone).</summary>
    [HttpPost("{id:guid}/block")]
    public Task<CustomerDetailsDto> Block(Guid id, BlockRequest body, CancellationToken ct) =>
        sender.Send(new BlockCustomerCommand(id, body.Reason), ct);

    [HttpPost("{id:guid}/unblock")]
    public Task<CustomerDetailsDto> Unblock(Guid id, CancellationToken ct) =>
        sender.Send(new UnblockCustomerCommand(id), ct);
}
