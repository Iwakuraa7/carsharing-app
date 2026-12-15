namespace Carsharing.Domain.Users;

/// <summary>A photo of an identity document, stored in object storage under <see cref="ObjectKey"/>.</summary>
public class UserDocument
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public DocumentType Type { get; set; }
    public string ObjectKey { get; set; } = string.Empty;
    public string ContentType { get; set; } = string.Empty;
    public DateTime UploadedAt { get; set; }
}

public enum DocumentType
{
    IdCardFront,
    IdCardBack,
    DriverLicenseFront,
    DriverLicenseBack,
    Selfie
}
