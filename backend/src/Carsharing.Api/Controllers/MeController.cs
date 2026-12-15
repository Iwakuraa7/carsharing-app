using Carsharing.Application.Features.Profile;
using Carsharing.Application.Features.Profile.SubmitVerification;
using Carsharing.Application.Features.Profile.UpdateProfile;
using Carsharing.Application.Features.Profile.UploadDocument;
using Carsharing.Domain.Users;
using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Controllers;

/// <summary>The signed-in customer's own profile, documents and verification.</summary>
[ApiController]
[Authorize]
[Route("api/me")]
public class MeController(ISender mediator) : ControllerBase
{
    [HttpGet]
    public Task<UserDto> Get(CancellationToken ct) => mediator.Send(new GetMeQuery(), ct);

    [HttpPut("profile")]
    public Task<UserDto> UpdateProfile(UpdateProfileCommand command, CancellationToken ct) =>
        mediator.Send(command, ct);

    /// <summary>Upload or replace one document photo (multipart field name: <c>file</c>).</summary>
    [HttpPut("documents/{type}")]
    [RequestSizeLimit(UploadDocumentCommandValidator.MaxBytes + 1024 * 1024)]
    public async Task<UserDto> UploadDocument(DocumentType type, IFormFile file, CancellationToken ct)
    {
        await using var stream = file.OpenReadStream();
        return await mediator.Send(new UploadDocumentCommand(type, stream, file.Length, file.ContentType), ct);
    }

    [HttpPost("verification")]
    public Task<UserDto> SubmitVerification(CancellationToken ct) =>
        mediator.Send(new SubmitVerificationCommand(), ct);
}
