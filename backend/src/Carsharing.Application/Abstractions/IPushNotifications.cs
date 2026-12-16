namespace Carsharing.Application.Abstractions;

/// <param name="Data">Read by the app when the notification is tapped, e.g. { "rentalId": "..." }.</param>
public record PushMessage(string Title, string Body, IReadOnlyDictionary<string, string>? Data = null);

/// <summary>
/// Queues a push notification for all of a user's phones. Returns at once: the message is sent in the
/// background, so a slow push service never slows down a request. Call it after the change is saved.
/// </summary>
public interface IPushNotifications
{
    void Enqueue(Guid userId, PushMessage message);
}

/// <param name="Token">The Expo push token of one phone.</param>
public record PushTicket(string Token, PushMessage Message);

/// <param name="DeadTokens">Tokens the push service no longer accepts (app uninstalled); they should be deleted.</param>
public record PushSendResult(IReadOnlyList<string> DeadTokens);

/// <summary>The push service itself (Expo, or a logger in development).</summary>
public interface IPushGateway
{
    Task<PushSendResult> SendAsync(IReadOnlyList<PushTicket> tickets, CancellationToken ct);
}
