using Carsharing.Domain.Common;

namespace Carsharing.Domain.Users;

public class User
{
    public const int MinimumDriverAge = 21;

    /// <summary>Every document type a customer must upload before submitting for verification.</summary>
    public static readonly IReadOnlyList<DocumentType> RequiredDocuments =
    [
        DocumentType.IdCardFront,
        DocumentType.IdCardBack,
        DocumentType.DriverLicenseFront,
        DocumentType.DriverLicenseBack,
        DocumentType.Selfie
    ];

    public Guid Id { get; set; }

    /// <summary>E.164 format, e.g. +996555123456.</summary>
    public string PhoneNumber { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Customer;

    public string? FullName { get; set; }
    public DateOnly? DateOfBirth { get; set; }

    public VerificationStatus VerificationStatus { get; set; } = VerificationStatus.NotSubmitted;
    public string? RejectionReason { get; set; }
    public DateTime? SubmittedAt { get; set; }
    public DateTime? ReviewedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    /// <summary>Set by an operator (unpaid damage, fraud, dangerous driving). A blocked customer can't book.</summary>
    public DateTime? BlockedAt { get; set; }
    public string? BlockReason { get; set; }
    public bool IsBlocked => BlockedAt is not null;

    public List<UserDocument> Documents { get; set; } = [];

    /// <summary>Profile and documents can be changed only before submitting or after a rejection.</summary>
    public bool CanEditVerificationData =>
        VerificationStatus is VerificationStatus.NotSubmitted or VerificationStatus.Rejected;

    public void UpdateProfile(string fullName, DateOnly dateOfBirth)
    {
        EnsureEditable();
        FullName = fullName.Trim();
        DateOfBirth = dateOfBirth;
    }

    public void SetDocument(DocumentType type, string objectKey, string contentType, DateTime now)
    {
        EnsureEditable();

        var existing = Documents.FirstOrDefault(d => d.Type == type);
        if (existing is null)
        {
            Documents.Add(new UserDocument
            {
                Id = Guid.NewGuid(),
                UserId = Id,
                Type = type,
                ObjectKey = objectKey,
                ContentType = contentType,
                UploadedAt = now
            });
        }
        else
        {
            existing.ObjectKey = objectKey;
            existing.ContentType = contentType;
            existing.UploadedAt = now;
        }
    }

    public IReadOnlyList<DocumentType> MissingDocuments() =>
        RequiredDocuments.Where(t => Documents.All(d => d.Type != t)).ToList();

    public void SubmitForVerification(DateTime now)
    {
        EnsureEditable();

        if (string.IsNullOrWhiteSpace(FullName) || DateOfBirth is null)
            throw new DomainException("Fill in your full name and date of birth first.");

        if (AgeOn(DateOnly.FromDateTime(now)) < MinimumDriverAge)
            throw new DomainException($"You must be at least {MinimumDriverAge} years old.");

        var missing = MissingDocuments();
        if (missing.Count > 0)
            throw new DomainException($"Missing documents: {string.Join(", ", missing)}.");

        VerificationStatus = VerificationStatus.Pending;
        RejectionReason = null;
        SubmittedAt = now;
        ReviewedAt = null;
    }

    public void Approve(DateTime now)
    {
        if (VerificationStatus != VerificationStatus.Pending)
            throw new DomainException("Only pending users can be approved.");

        VerificationStatus = VerificationStatus.Approved;
        RejectionReason = null;
        ReviewedAt = now;
    }

    public void Reject(string reason, DateTime now)
    {
        if (VerificationStatus != VerificationStatus.Pending)
            throw new DomainException("Only pending users can be rejected.");

        VerificationStatus = VerificationStatus.Rejected;
        RejectionReason = reason.Trim();
        ReviewedAt = now;
    }

    public void Block(string reason, DateTime now)
    {
        if (Role != UserRole.Customer) throw new DomainException("Only customer accounts can be blocked.");
        if (string.IsNullOrWhiteSpace(reason)) throw new DomainException("Say why the account is blocked.");
        BlockedAt ??= now;
        BlockReason = reason.Trim();
    }

    public void Unblock()
    {
        BlockedAt = null;
        BlockReason = null;
    }

    public int AgeOn(DateOnly date)
    {
        if (DateOfBirth is not { } dob) return 0;
        var age = date.Year - dob.Year;
        if (dob > date.AddYears(-age)) age--;
        return age;
    }

    private void EnsureEditable()
    {
        if (!CanEditVerificationData)
            throw new DomainException(VerificationStatus == VerificationStatus.Pending
                ? "Your documents are being reviewed and can't be changed right now."
                : "Your account is already verified.");
    }
}

public enum UserRole
{
    Customer,
    Admin
}

public enum VerificationStatus
{
    NotSubmitted,
    Pending,
    Approved,
    Rejected
}
