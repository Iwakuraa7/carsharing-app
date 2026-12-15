using Carsharing.Application.Abstractions;
using Carsharing.Application.Features.Admin.Users;
using Carsharing.Application.Features.Profile.SubmitVerification;
using Carsharing.Application.Features.Profile.UpdateProfile;
using Carsharing.Application.Features.Profile.UploadDocument;
using Carsharing.Domain.Common;
using Carsharing.Domain.Users;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Carsharing.Tests;

/// <summary>Profile → documents → submit → admin review, through the real handlers.</summary>
public class VerificationFlowTests
{
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 15, 10, 0, 0, TimeSpan.Zero));
    private readonly FakeStorage _storage = new();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly string _dbName = Guid.NewGuid().ToString();

    public VerificationFlowTests()
    {
        using var db = NewDb();
        db.Users.Add(new User { Id = _userId, PhoneNumber = "+996555123456", CreatedAt = _clock.GetUtcNow().UtcDateTime });
        db.SaveChanges();
    }

    // A fresh context per step, like one HTTP request each, so change tracking matches production.
    private TestDbContext NewDb() =>
        new(new DbContextOptionsBuilder<TestDbContext>().UseInMemoryDatabase(_dbName).Options);

    private async Task Upload(DocumentType type)
    {
        await using var db = NewDb();
        await new UploadDocumentHandler(db, new FixedUser(_userId), _storage, _clock)
            .Handle(new UploadDocumentCommand(type, new MemoryStream([1, 2, 3]), 3, "image/jpeg"), default);
    }

    private async Task FillProfileAndDocuments()
    {
        await using (var db = NewDb())
            await new UpdateProfileHandler(db, new FixedUser(_userId))
                .Handle(new UpdateProfileCommand("Aibek Toktogulov", new DateOnly(1998, 5, 20)), default);

        foreach (var type in User.RequiredDocuments) await Upload(type);
    }

    private async Task<VerificationStatus> Submit()
    {
        await using var db = NewDb();
        var user = await new SubmitVerificationHandler(db, new FixedUser(_userId), _clock)
            .Handle(new SubmitVerificationCommand(), default);
        return user.VerificationStatus;
    }

    [Fact]
    public async Task Uploading_documents_inserts_rows_and_stores_files()
    {
        await FillProfileAndDocuments();

        await using var db = NewDb();
        Assert.Equal(5, await db.UserDocuments.CountAsync(d => d.UserId == _userId));
        Assert.Equal(5, _storage.Objects.Count);
    }

    [Fact]
    public async Task Replacing_a_document_deletes_the_old_file()
    {
        await Upload(DocumentType.Selfie);
        var firstKey = _storage.Objects.Keys.Single();

        await Upload(DocumentType.Selfie);

        await using var db = NewDb();
        Assert.Equal(1, await db.UserDocuments.CountAsync());
        Assert.DoesNotContain(firstKey, _storage.Objects.Keys);
        Assert.Single(_storage.Objects);
    }

    [Fact]
    public async Task Full_review_cycle()
    {
        await FillProfileAndDocuments();
        Assert.Equal(VerificationStatus.Pending, await Submit());

        // Documents are locked while an operator is reviewing them.
        await Assert.ThrowsAsync<DomainException>(() => Upload(DocumentType.Selfie));

        await using (var db = NewDb())
            await new RejectUserHandler(db, _clock).Handle(new RejectUserCommand(_userId, "Selfie is blurry"), default);

        await Upload(DocumentType.Selfie);
        Assert.Equal(VerificationStatus.Pending, await Submit());

        await using (var db = NewDb())
        {
            var approved = await new ApproveUserHandler(db, _clock).Handle(new ApproveUserCommand(_userId), default);
            Assert.Equal(VerificationStatus.Approved, approved.VerificationStatus);
        }
    }

    private class FixedUser(Guid id) : ICurrentUser
    {
        public Guid Id { get; } = id;
    }

    private class FakeStorage : IFileStorage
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
}
