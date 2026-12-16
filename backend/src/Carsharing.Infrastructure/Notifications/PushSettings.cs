namespace Carsharing.Infrastructure.Notifications;

public class PushSettings
{
    public const string SectionName = "Push";

    /// <summary>"Expo" sends through Expo's push service; "Log" only writes notifications to the log.</summary>
    public string Provider { get; set; } = "Expo";

    /// <summary>Optional. Needed only if "enhanced push security" is turned on for the Expo project.</summary>
    public string? ExpoAccessToken { get; set; }
}
