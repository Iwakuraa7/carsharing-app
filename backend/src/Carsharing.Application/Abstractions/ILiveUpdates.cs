namespace Carsharing.Application.Abstractions;

/// <summary>
/// Sends real-time events to connected apps (SignalR in the API). Best effort: a message to someone who
/// isn't connected is simply lost, so clients reload their data when they (re)connect.
/// </summary>
public interface ILiveUpdates
{
    /// <summary>Every app the user has open (phone, web).</summary>
    Task ToUserAsync(Guid userId, string eventName, object message, CancellationToken ct = default);

    /// <summary>Every open admin panel.</summary>
    Task ToOperatorsAsync(string eventName, object message, CancellationToken ct = default);

    /// <summary>Every connected app.</summary>
    Task ToEveryoneAsync(string eventName, object message, CancellationToken ct = default);
}
