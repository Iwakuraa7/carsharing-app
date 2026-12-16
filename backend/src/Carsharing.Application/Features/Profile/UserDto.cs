using Carsharing.Domain.Users;

namespace Carsharing.Application.Features.Profile;

public record UserDto(
    Guid Id,
    string PhoneNumber,
    UserRole Role,
    string? FullName,
    DateOnly? DateOfBirth,
    VerificationStatus VerificationStatus,
    string? RejectionReason,
    IReadOnlyList<DocumentType> UploadedDocuments,
    IReadOnlyList<DocumentType> MissingDocuments,
    bool IsBlocked,
    string? BlockReason)
{
    /// <summary>Requires <see cref="User.Documents"/> to be loaded.</summary>
    public static UserDto From(User user) => new(
        user.Id,
        user.PhoneNumber,
        user.Role,
        user.FullName,
        user.DateOfBirth,
        user.VerificationStatus,
        user.RejectionReason,
        user.Documents.Select(d => d.Type).Order().ToList(),
        user.MissingDocuments(),
        user.IsBlocked,
        user.BlockReason);
}
