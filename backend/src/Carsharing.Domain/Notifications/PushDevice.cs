namespace Carsharing.Domain.Notifications;

/// <summary>
/// A phone that can receive push notifications for a user: the Expo push token the app registered.
/// One token belongs to one user at a time; signing in on the same phone as someone else moves it.
/// </summary>
public class PushDevice
{
    public const int MaxTokenLength = 200;

    public Guid Id { get; set; }
    public Guid UserId { get; set; }

    /// <summary>"ExponentPushToken[...]".</summary>
    public string Token { get; set; } = string.Empty;

    /// <summary>"ios", "android" or "web", for support only.</summary>
    public string Platform { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    /// <summary>The last time the app registered this token (it does so on every launch).</summary>
    public DateTime LastSeenAt { get; set; }
}
