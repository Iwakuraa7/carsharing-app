using System.Threading.Channels;
using Carsharing.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Carsharing.Infrastructure.Notifications;

/// <summary>
/// In-memory queue between request handlers and <see cref="PushDispatchService"/>. Notifications still queued
/// when the API stops are lost, which is fine for reminders; a bigger system would use a durable outbox.
/// </summary>
public class PushQueue(ILogger<PushQueue> logger) : IPushNotifications
{
    private readonly Channel<(Guid UserId, PushMessage Message)> _channel =
        Channel.CreateBounded<(Guid, PushMessage)>(new BoundedChannelOptions(10_000)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });

    public ChannelReader<(Guid UserId, PushMessage Message)> Reader => _channel.Reader;

    public void Enqueue(Guid userId, PushMessage message)
    {
        if (!_channel.Writer.TryWrite((userId, message)))
            logger.LogWarning("Push queue is closed; dropped \"{Title}\" for {UserId}", message.Title, userId);
    }
}
