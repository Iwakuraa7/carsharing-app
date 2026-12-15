namespace Carsharing.Application.Abstractions;

/// <summary>The signed-in user of the current request.</summary>
public interface ICurrentUser
{
    /// <summary>Throws <see cref="Common.Exceptions.UnauthorizedException"/> when nobody is signed in.</summary>
    Guid Id { get; }
}
