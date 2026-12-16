using Carsharing.Domain.Common;

namespace Carsharing.Domain.Damage;

/// <summary>
/// Damage or dirt on a car, with photos. Customers report it during the inspection (so they aren't blamed
/// for it) or during a trip (an accident); operators review every report.
/// </summary>
public class DamageReport
{
    public const int MaxPhotos = 6;
    public const int MaxDescriptionLength = 1000;

    public Guid Id { get; set; }
    public Guid CarId { get; set; }

    /// <summary>The rental it was reported in.</summary>
    public Guid? RentalId { get; set; }
    public Guid ReporterId { get; set; }

    /// <summary>The rental status when it was reported: Inspection means "found before driving".</summary>
    public bool FoundAtInspection { get; set; }

    public DamageArea Area { get; set; }
    public string Description { get; set; } = "";
    public DamageStatus Status { get; set; } = DamageStatus.New;
    public DateTime CreatedAt { get; set; }

    public DateTime? ReviewedAt { get; set; }
    public Guid? ReviewedById { get; set; }

    /// <summary>The operator's note: what was decided and why.</summary>
    public string? ReviewNote { get; set; }

    public List<DamagePhoto> Photos { get; set; } = [];

    public bool IsOpen => Status is DamageStatus.New or DamageStatus.Confirmed;

    public static DamageReport Create(Guid carId, Guid? rentalId, Guid reporterId, bool foundAtInspection,
        DamageArea area, string description, DateTime now)
    {
        description = description.Trim();
        if (description.Length == 0) throw new DomainException("Describe the damage.");
        if (description.Length > MaxDescriptionLength)
            throw new DomainException($"The description can be at most {MaxDescriptionLength} characters.");

        return new DamageReport
        {
            Id = Guid.NewGuid(), CarId = carId, RentalId = rentalId, ReporterId = reporterId,
            FoundAtInspection = foundAtInspection, Area = area, Description = description, CreatedAt = now
        };
    }

    public DamagePhoto AddPhoto(string objectKey, string contentType, DateTime now)
    {
        if (Photos.Count >= MaxPhotos) throw new DomainException($"Add at most {MaxPhotos} photos.");
        var photo = new DamagePhoto
        {
            Id = Guid.NewGuid(), ReportId = Id, ObjectKey = objectKey, ContentType = contentType, CreatedAt = now
        };
        Photos.Add(photo);
        return photo;
    }

    /// <summary>
    /// An operator's decision. Confirmed: the damage is real (still to be repaired). Dismissed: no damage, or a
    /// duplicate. Repaired: fixed, the car no longer has it.
    /// </summary>
    public void Review(DamageStatus status, string? note, Guid operatorId, DateTime now)
    {
        if (status == DamageStatus.New) throw new DomainException("Choose a decision.");
        if (Status == DamageStatus.Repaired) throw new DomainException("This damage has already been repaired.");
        Status = status;
        ReviewNote = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        ReviewedAt = now;
        ReviewedById = operatorId;
    }
}

public class DamagePhoto
{
    public Guid Id { get; set; }
    public Guid ReportId { get; set; }
    public string ObjectKey { get; set; } = "";
    public string ContentType { get; set; } = "";
    public DateTime CreatedAt { get; set; }
}

public enum DamageArea
{
    Front,
    Rear,
    LeftSide,
    RightSide,
    Roof,
    Wheels,
    Glass,
    Interior,
    Other
}

public enum DamageStatus
{
    /// <summary>Waiting for an operator.</summary>
    New,
    Confirmed,
    Dismissed,
    Repaired
}
