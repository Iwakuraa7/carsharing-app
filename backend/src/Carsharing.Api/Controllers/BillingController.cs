using Carsharing.Application.Features.Billing;
using Carsharing.Application.Features.Rentals;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>The customer's bank cards and unpaid trips.</summary>
[ApiController]
[Authorize]
public class BillingController(ISender sender) : ControllerBase
{
    /// <summary>Cards, unpaid trips and the booking deposit.</summary>
    [HttpGet("api/me/billing")]
    public Task<BillingDto> Get(CancellationToken ct) => sender.Send(new GetBillingQuery(), ct);

    public record AddCardRequest(string Number, int ExpMonth, int ExpYear, string Cvc);

    /// <summary>Add a card. The number and CVC are passed to the payment provider and not stored.</summary>
    [HttpPost("api/me/cards")]
    public Task<PaymentCardDto> AddCard(AddCardRequest body, CancellationToken ct) =>
        sender.Send(new AddCardCommand(body.Number, body.ExpMonth, body.ExpYear, body.Cvc), ct);

    [HttpPut("api/me/cards/{id:guid}/default")]
    public async Task<IActionResult> SetDefault(Guid id, CancellationToken ct)
    {
        await sender.Send(new SetDefaultCardCommand(id), ct);
        return NoContent();
    }

    [HttpDelete("api/me/cards/{id:guid}")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken ct)
    {
        await sender.Send(new RemoveCardCommand(id), ct);
        return NoContent();
    }

    public record PayRequest(Guid? CardId);

    /// <summary>Pay what is owed for a trip the bank refused earlier.</summary>
    [HttpPost("api/rentals/{id:guid}/pay")]
    public Task<RentalDto> Pay(Guid id, PayRequest? body, CancellationToken ct) =>
        sender.Send(new PayRentalCommand(id, body?.CardId), ct);
}
