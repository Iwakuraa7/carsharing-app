namespace Carsharing.Application.Common.Settings;

public class JwtSettings
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "carsharing";
    public string Audience { get; set; } = "carsharing-clients";

    /// <summary>HMAC key, at least 32 characters. Keep the real one out of source control.</summary>
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenMinutes { get; set; } = 30;
    public int RefreshTokenDays { get; set; } = 30;
}

public class OtpSettings
{
    public const string SectionName = "Otp";

    public int CodeLength { get; set; } = 6;
    public int LifetimeMinutes { get; set; } = 5;
    public int MaxAttempts { get; set; } = 5;
    public int ResendCooldownSeconds { get; set; } = 60;

    /// <summary>Development only: return the code in the API response so you can sign in without SMS.</summary>
    public bool ExposeCodeInResponse { get; set; }
}

public class AdminSettings
{
    public const string SectionName = "Admin";

    /// <summary>Phone numbers that get the Admin role when they sign in.</summary>
    public string[] PhoneNumbers { get; set; } = [];
}
