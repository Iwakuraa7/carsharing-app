using Carsharing.Application.Features.Admin.Users;
using Carsharing.Application.Features.Profile;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>Operator tools: the verification queue and review of customers' documents.</summary>
[ApiController]
[Authorize(Roles = nameof(UserRole.Admin))]
[Route("api/admin/users")]
public class AdminUsersController(ISender mediator) : ControllerBase
{
    [HttpGet]
    public Task<PagedResult<AdminUserListItem>> List(
        [FromQuery] VerificationStatus? status,
        [FromQuery] string? search,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default) =>
        mediator.Send(new GetUsersQuery(status, search, page, pageSize), ct);

    [HttpGet("{id:guid}")]
    public Task<AdminUserDetails> Get(Guid id, CancellationToken ct) =>
        mediator.Send(new GetUserDetailsQuery(id), ct);

    [HttpGet("{id:guid}/documents/{type}")]
    public async Task<IActionResult> GetDocument(Guid id, DocumentType type, CancellationToken ct)
    {
        var file = await mediator.Send(new GetUserDocumentQuery(id, type), ct);
        Response.Headers.CacheControl = "private, no-store";
        return File(file.Content, file.ContentType);
    }

    [HttpPost("{id:guid}/approve")]
    public Task<UserDto> Approve(Guid id, CancellationToken ct) =>
        mediator.Send(new ApproveUserCommand(id), ct);

    public record RejectRequest(string Reason);

    [HttpPost("{id:guid}/reject")]
    public Task<UserDto> Reject(Guid id, RejectRequest body, CancellationToken ct) =>
        mediator.Send(new RejectUserCommand(id, body.Reason), ct);
}
