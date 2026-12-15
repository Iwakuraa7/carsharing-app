using Carsharing.Domain.Common;
using Carsharing.Domain.Users;

namespace Carsharing.Tests;

public class UserVerificationTests
{
    private static readonly DateTime Now = new(2026, 12, 15, 10, 0, 0, DateTimeKind.Utc);

    private static User ReadyUser(DateOnly? dateOfBirth = null)
    {
        var user = new User { Id = Guid.NewGuid(), PhoneNumber = "+996555123456" };
        user.UpdateProfile("Aibek Toktogulov", dateOfBirth ?? new DateOnly(1998, 5, 20));
        foreach (var type in User.RequiredDocuments)
            user.SetDocument(type, $"key-{type}", "image/jpeg", Now);
        return user;
    }

    [Fact]
    public void Submit_moves_user_to_pending()
    {
        var user = ReadyUser();

        user.SubmitForVerification(Now);

        Assert.Equal(VerificationStatus.Pending, user.VerificationStatus);
        Assert.Equal(Now, user.SubmittedAt);
    }

    [Fact]
    public void Submit_fails_when_a_document_is_missing()
    {
        var user = new User { Id = Guid.NewGuid() };
        user.UpdateProfile("Aibek Toktogulov", new DateOnly(1998, 5, 20));
        user.SetDocument(DocumentType.IdCardFront, "k", "image/jpeg", Now);

        var ex = Assert.Throws<DomainException>(() => user.SubmitForVerification(Now));
        Assert.Contains(nameof(DocumentType.Selfie), ex.Message);
    }

    [Fact]
    public void Submit_fails_when_user_is_under_21()
    {
        // Turns 21 tomorrow.
        var user = ReadyUser(new DateOnly(2005, 12, 16));

        Assert.Throws<DomainException>(() => user.SubmitForVerification(Now));
    }

    [Fact]
    public void Documents_are_locked_while_pending_and_after_approval()
    {
        var user = ReadyUser();
        user.SubmitForVerification(Now);

        Assert.Throws<DomainException>(() => user.SetDocument(DocumentType.Selfie, "new", "image/jpeg", Now));

        user.Approve(Now);
        Assert.Throws<DomainException>(() => user.UpdateProfile("Other Name", new DateOnly(1990, 1, 1)));
    }

    [Fact]
    public void Rejected_user_can_fix_documents_and_resubmit()
    {
        var user = ReadyUser();
        user.SubmitForVerification(Now);
        user.Reject("Selfie is blurry", Now);

        Assert.Equal("Selfie is blurry", user.RejectionReason);

        user.SetDocument(DocumentType.Selfie, "better-selfie", "image/jpeg", Now);
        user.SubmitForVerification(Now);

        Assert.Equal(VerificationStatus.Pending, user.VerificationStatus);
        Assert.Null(user.RejectionReason);
        Assert.Equal("better-selfie", user.Documents.Single(d => d.Type == DocumentType.Selfie).ObjectKey);
    }

    [Fact]
    public void Only_pending_users_can_be_reviewed()
    {
        var user = ReadyUser();

        Assert.Throws<DomainException>(() => user.Approve(Now));
        Assert.Throws<DomainException>(() => user.Reject("no", Now));
    }
}
