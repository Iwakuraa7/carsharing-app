using Carsharing.Application.Features.Admin.Payments;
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

    /// <summary>One rental with its timeline and payments.</summary>
    [HttpGet("{id:guid}")]
    public Task<AdminRentalDetailDto> GetOne(Guid id, CancellationToken ct) =>
        sender.Send(new GetRentalDetailQuery(id), ct);

    /// <summary>End a rental on the customer's behalf (no zone check). The car is locked and immobilised.</summary>
    [HttpPost("{id:guid}/end")]
    public Task<AdminRentalDto> End(Guid id, CancellationToken ct) =>
        sender.Send(new EndRentalByOperatorCommand(id), ct);

    public record RefundRequest(long AmountTyiyn, string Reason);

    /// <summary>Return money for a paid rental (all or part of it).</summary>
    [HttpPost("{id:guid}/refund")]
    public Task<AdminRentalDto> Refund(Guid id, RefundRequest body, CancellationToken ct) =>
        sender.Send(new RefundRentalCommand(id, body.AmountTyiyn, body.Reason), ct);

    /// <summary>Try the customer's card again for an unpaid rental.</summary>
    [HttpPost("{id:guid}/charge")]
    public Task<AdminRentalDto> RetryCharge(Guid id, CancellationToken ct) =>
        sender.Send(new RetryRentalChargeCommand(id), ct);
}
