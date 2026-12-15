using Carsharing.Application.Abstractions;
using Carsharing.Application.Common.Exceptions;
using Carsharing.Domain.Payments;
using Carsharing.Domain.Rentals;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace Carsharing.Application.Features.Billing;

public record PaymentCardDto(Guid Id, string Brand, string Last4, int ExpMonth, int ExpYear, bool IsDefault, bool IsExpired)
{
    public static PaymentCardDto From(PaymentCard c, DateTime now) =>
        new(c.Id, c.Brand, c.Last4, c.ExpMonth, c.ExpYear, c.IsDefault, c.IsExpiredAt(now));
}

// ---- Add a card ----

/// <summary>The card number and CVC go straight to the payment provider and are never stored.</summary>
public record AddCardCommand(string Number, int ExpMonth, int ExpYear, string Cvc) : IRequest<PaymentCardDto>
{
    public override string ToString() => $"AddCardCommand {{ Exp = {ExpMonth}/{ExpYear} }}"; // keep the number out of logs
}

public class AddCardValidator : AbstractValidator<AddCardCommand>
{
    public AddCardValidator()
    {
        RuleFor(x => x.Number)
            .Must(n => Digits(n).Length is >= 12 and <= 19 && n.All(ch => char.IsDigit(ch) || ch is ' ' or '-'))
            .WithMessage("Enter the 16-digit card number.");
        RuleFor(x => x.ExpMonth).InclusiveBetween(1, 12).WithMessage("Enter a month from 01 to 12.");
        RuleFor(x => x.ExpYear).InclusiveBetween(2000, 2099).WithMessage("Enter the expiry year.");
        RuleFor(x => x.Cvc).Matches(@"^\d{3,4}$").WithMessage("Enter the 3 digits from the back of the card.");
    }

    public static string Digits(string? number) => new((number ?? "").Where(char.IsDigit).ToArray());
}

public class AddCardHandler(IApplicationDbContext db, ICurrentUser currentUser, IPaymentProvider provider, TimeProvider clock)
    : IRequestHandler<AddCardCommand, PaymentCardDto>
{
    public async Task<PaymentCardDto> Handle(AddCardCommand request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (PaymentCard.IsExpired(request.ExpMonth, request.ExpYear, now))
            throw new ConflictException("This card has expired.");

        var userId = currentUser.Id;
        var cards = await db.PaymentCards.Where(c => c.UserId == userId && c.RemovedAt == null).ToListAsync(ct);
        if (cards.Count >= PaymentCard.MaxCardsPerUser)
            throw new ConflictException($"You can keep up to {PaymentCard.MaxCardsPerUser} cards. Remove one first.");

        var number = AddCardValidator.Digits(request.Number);
        if (cards.Any(c => c.Last4 == number[^4..] && c.ExpMonth == request.ExpMonth && c.ExpYear == request.ExpYear))
            throw new ConflictException("This card is already added.");

        var result = await provider.AddCardAsync(new CardDetails(number, request.ExpMonth, request.ExpYear, request.Cvc), ct);
        if (!result.Success)
            throw new PaymentRequiredException(result.Error ?? "The bank declined this card.", "card_declined");

        var card = new PaymentCard
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ProviderToken = result.Token!,
            Brand = result.Brand ?? "Card",
            Last4 = result.Last4 ?? number[^4..],
            ExpMonth = request.ExpMonth,
            ExpYear = request.ExpYear,
            IsDefault = cards.Count == 0, // the first card becomes the default
            CreatedAt = now
        };
        db.PaymentCards.Add(card);
        await db.SaveChangesAsync(ct);
        return PaymentCardDto.From(card, now);
    }
}

// ---- Choose the default card ----

public record SetDefaultCardCommand(Guid CardId) : IRequest<Unit>;

public class SetDefaultCardHandler(IApplicationDbContext db, ICurrentUser currentUser) : IRequestHandler<SetDefaultCardCommand, Unit>
{
    public async Task<Unit> Handle(SetDefaultCardCommand request, CancellationToken ct)
    {
        var cards = await db.PaymentCards.Where(c => c.UserId == currentUser.Id && c.RemovedAt == null).ToListAsync(ct);
        if (cards.All(c => c.Id != request.CardId)) throw new NotFoundException("Card not found.");

        foreach (var card in cards) card.IsDefault = card.Id == request.CardId;
        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}

// ---- Remove a card ----

public record RemoveCardCommand(Guid CardId) : IRequest<Unit>;

public class RemoveCardHandler(IApplicationDbContext db, ICurrentUser currentUser, TimeProvider clock)
    : IRequestHandler<RemoveCardCommand, Unit>
{
    public async Task<Unit> Handle(RemoveCardCommand request, CancellationToken ct)
    {
        var userId = currentUser.Id;
        var cards = await db.PaymentCards.Where(c => c.UserId == userId && c.RemovedAt == null).ToListAsync(ct);
        var card = cards.FirstOrDefault(c => c.Id == request.CardId) ?? throw new NotFoundException("Card not found.");

        if (await db.Rentals.AnyAsync(r => r.PaymentCardId == card.Id &&
                (Rental.ActiveStatuses.Contains(r.Status) || r.PaymentStatus == PaymentStatus.Pending), ct))
            throw new ConflictException("This card is paying for your current trip. Remove it after the trip.");

        card.RemovedAt = clock.GetUtcNow().UtcDateTime;
        card.IsDefault = false;
        if (cards.Where(c => c != card).OrderByDescending(c => c.CreatedAt).FirstOrDefault() is { } next
            && cards.All(c => !c.IsDefault))
            next.IsDefault = true;

        await db.SaveChangesAsync(ct);
        return Unit.Value;
    }
}
