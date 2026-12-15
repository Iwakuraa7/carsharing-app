using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Application.Features.Profile;
using Carsharing.Domain.Users;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Admin.Users;

public record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);

public record AdminUserListItem(
    Guid Id,
    string PhoneNumber,
    string? FullName,
    UserRole Role,
    VerificationStatus VerificationStatus,
    DateTime CreatedAt,
    DateTime? SubmittedAt);

/// <summary>Users for the admin panel. Pending users come oldest-submitted first, so the queue is fair.</summary>
public record GetUsersQuery(VerificationStatus? Status, string? Search, int Page = 1, int PageSize = 20)
    : IRequest<PagedResult<AdminUserListItem>>;

public class GetUsersQueryValidator : AbstractValidator<GetUsersQuery>
{
    public GetUsersQueryValidator()
    {
        RuleFor(x => x.Page).GreaterThanOrEqualTo(1);
        RuleFor(x => x.PageSize).InclusiveBetween(1, 100);
    }
}

public class GetUsersHandler(IApplicationDbContext db) : IRequestHandler<GetUsersQuery, PagedResult<AdminUserListItem>>
{
    public async Task<PagedResult<AdminUserListItem>> Handle(GetUsersQuery request, CancellationToken ct)
    {
        var query = db.Users.AsNoTracking();

        if (request.Status is { } status)
            query = query.Where(u => u.VerificationStatus == status);

        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim().ToLower();
            query = query.Where(u => u.PhoneNumber.Contains(term) || (u.FullName != null && u.FullName.ToLower().Contains(term)));
        }

        query = request.Status == VerificationStatus.Pending
            ? query.OrderBy(u => u.SubmittedAt)
            : query.OrderByDescending(u => u.CreatedAt);

        var total = await query.CountAsync(ct);
        var items = await query
            .Skip((request.Page - 1) * request.PageSize)
            .Take(request.PageSize)
            .Select(u => new AdminUserListItem(
                u.Id, u.PhoneNumber, u.FullName, u.Role, u.VerificationStatus, u.CreatedAt, u.SubmittedAt))
            .ToListAsync(ct);

        return new PagedResult<AdminUserListItem>(items, request.Page, request.PageSize, total);
    }
}

public record AdminUserDetails(UserDto User, int Age, DateTime CreatedAt, DateTime? SubmittedAt, DateTime? ReviewedAt);

public record GetUserDetailsQuery(Guid UserId) : IRequest<AdminUserDetails>;

public class GetUserDetailsHandler(IApplicationDbContext db, TimeProvider clock)
    : IRequestHandler<GetUserDetailsQuery, AdminUserDetails>
{
    public async Task<AdminUserDetails> Handle(GetUserDetailsQuery request, CancellationToken ct)
    {
        var user = await db.Users.AsNoTracking().Include(u => u.Documents)
            .FirstOrDefaultAsync(u => u.Id == request.UserId, ct)
            ?? throw new NotFoundException("User not found.");

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return new AdminUserDetails(UserDto.From(user), user.AgeOn(today), user.CreatedAt, user.SubmittedAt, user.ReviewedAt);
    }
}

public record DocumentFile(Stream Content, string ContentType);

/// <summary>Streams a user's document photo to an admin. Photos are never publicly reachable.</summary>
public record GetUserDocumentQuery(Guid UserId, DocumentType Type) : IRequest<DocumentFile>;

public class GetUserDocumentHandler(IApplicationDbContext db, IFileStorage storage)
    : IRequestHandler<GetUserDocumentQuery, DocumentFile>
{
    public async Task<DocumentFile> Handle(GetUserDocumentQuery request, CancellationToken ct)
    {
        var document = await db.UserDocuments.AsNoTracking()
            .FirstOrDefaultAsync(d => d.UserId == request.UserId && d.Type == request.Type, ct)
            ?? throw new NotFoundException("Document not found.");

        return new DocumentFile(await storage.OpenReadAsync(document.ObjectKey, ct), document.ContentType);
    }
}
