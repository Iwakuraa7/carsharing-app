using Carsharing.Application.Features.Fines;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>The customer's fines.</summary>
[ApiController]
[Authorize]
[Route("api/me/fines")]
public class FinesController(ISender sender) : ControllerBase
{
    [HttpGet]
    public Task<List<FineDto>> Get(CancellationToken ct) => sender.Send(new GetMyFinesQuery(), ct);

    public record PayRequest(Guid? CardId);

    /// <summary>Pay a fine the bank refused when it was issued.</summary>
    [HttpPost("{id:guid}/pay")]
    public Task<FineDto> Pay(Guid id, PayRequest? body, CancellationToken ct) =>
        sender.Send(new PayFineCommand(id, body?.CardId), ct);
}
