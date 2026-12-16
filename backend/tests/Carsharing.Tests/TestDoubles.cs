using System.Collections.Concurrent;
using Carsharing.Application.Abstractions;

namespace Carsharing.Tests;

/// <summary>Remembers every live event instead of sending it over SignalR.</summary>
public class RecordingLiveUpdates : ILiveUpdates
{
    /// <param name="Audience">"user", "operators" or "everyone".</param>
    public record Event_(string Audience, Guid? UserId, string Event, object Message);

    private readonly ConcurrentQueue<Event_> _sent = new();
    public IReadOnlyList<Event_> Sent => _sent.ToList();

    public void Clear() => _sent.Clear();

    public IEnumerable<T> ToUser<T>(Guid userId, string eventName) =>
        Sent.Where(s => s.Audience == "user" && s.UserId == userId && s.Event == eventName).Select(s => (T)s.Message);

    public IEnumerable<T> ToOperators<T>(string eventName) =>
        Sent.Where(s => s.Audience == "operators" && s.Event == eventName).Select(s => (T)s.Message);

    public IEnumerable<T> ToEveryone<T>(string eventName) =>
        Sent.Where(s => s.Audience == "everyone" && s.Event == eventName).Select(s => (T)s.Message);

    public Task ToUserAsync(Guid userId, string eventName, object message, CancellationToken ct = default)
    {
        _sent.Enqueue(new("user", userId, eventName, message));
        return Task.CompletedTask;
    }

    public Task ToOperatorsAsync(string eventName, object message, CancellationToken ct = default)
    {
        _sent.Enqueue(new("operators", null, eventName, message));
        return Task.CompletedTask;
    }

    public Task ToEveryoneAsync(string eventName, object message, CancellationToken ct = default)
    {
        _sent.Enqueue(new("everyone", null, eventName, message));
        return Task.CompletedTask;
    }
}

/// <summary>Remembers queued push notifications instead of sending them.</summary>
public class RecordingPush : IPushNotifications
{
    private readonly ConcurrentQueue<(Guid UserId, PushMessage Message)> _queued = new();
    public IReadOnlyList<(Guid UserId, PushMessage Message)> Queued => _queued.ToList();

    public IReadOnlyList<PushMessage> To(Guid userId) => Queued.Where(q => q.UserId == userId).Select(q => q.Message).ToList();

    public void Enqueue(Guid userId, PushMessage message) => _queued.Enqueue((userId, message));
}

/// <summary>File storage in memory.</summary>
public class MemoryStorage : IFileStorage
{
    public Dictionary<string, byte[]> Objects { get; } = [];

    public async Task UploadAsync(string objectKey, Stream content, long length, string contentType, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, ct);
        Objects[objectKey] = buffer.ToArray();
    }

    public Task<Stream> OpenReadAsync(string objectKey, CancellationToken ct = default) =>
        Task.FromResult<Stream>(new MemoryStream(Objects[objectKey]));

    public Task DeleteAsync(string objectKey, CancellationToken ct = default)
    {
        Objects.Remove(objectKey);
        return Task.CompletedTask;
    }
}
