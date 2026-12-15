using Carsharing.Application.Abstractions;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;

namespace Carsharing.Application.Features.Profile.UploadDocument;

/// <summary>Uploads (or replaces) one document photo of the current user.</summary>
public record UploadDocumentCommand(DocumentType Type, Stream Content, long Length, string ContentType)
    : IRequest<UserDto>;

public class UploadDocumentCommandValidator : AbstractValidator<UploadDocumentCommand>
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public static readonly string[] AllowedContentTypes = ["image/jpeg", "image/png", "image/webp", "image/heic"];

    public UploadDocumentCommandValidator()
    {
        RuleFor(x => x.Type).IsInEnum();
        RuleFor(x => x.Length).GreaterThan(0).LessThanOrEqualTo(MaxBytes)
            .WithMessage("The photo must be smaller than 10 MB.");
        RuleFor(x => x.ContentType).Must(t => AllowedContentTypes.Contains(t.ToLowerInvariant()))
            .WithMessage("Upload a JPEG, PNG, WEBP or HEIC photo.");
    }
}

public class UploadDocumentHandler(
    IApplicationDbContext db,
    ICurrentUser currentUser,
    IFileStorage storage,
    TimeProvider clock) : IRequestHandler<UploadDocumentCommand, UserDto>
{
    public async Task<UserDto> Handle(UploadDocumentCommand request, CancellationToken ct)
    {
        var user = await db.LoadUserAsync(currentUser.Id, ct);
        var now = clock.GetUtcNow().UtcDateTime;

        var previousKey = user.Documents.FirstOrDefault(d => d.Type == request.Type)?.ObjectKey;
        var objectKey = $"users/{user.Id}/{request.Type}-{Guid.NewGuid():N}";

        // Domain check first, so a locked account never writes to storage.
        user.SetDocument(request.Type, objectKey, request.ContentType.ToLowerInvariant(), now);

        await storage.UploadAsync(objectKey, request.Content, request.Length, request.ContentType, ct);
        await db.SaveChangesAsync(ct);

        if (previousKey is not null) await storage.DeleteAsync(previousKey, ct);

        return UserDto.From(user);
    }
}
