using Carsharing.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Carsharing.Infrastructure.Notifications;

/// <summary>Development push "service": writes each notification to the backend log instead of sending it.</summary>
public class LoggingPushGateway(ILogger<LoggingPushGateway> logger) : IPushGateway
{
    public Task<PushSendResult> SendAsync(IReadOnlyList<PushTicket> tickets, CancellationToken ct)
    {
        foreach (var ticket in tickets)
            logger.LogWarning("Push to {Token}: {Title} — {Body}", Mask(ticket.Token), ticket.Message.Title, ticket.Message.Body);
        return Task.FromResult(new PushSendResult([]));
    }

    internal static string Mask(string token) => token.Length > 26 ? token[..22] + "…]" : token;
}
