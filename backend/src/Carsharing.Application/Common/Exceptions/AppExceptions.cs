namespace Carsharing.Application.Common.Exceptions;

/// <summary>404</summary>
public class NotFoundException(string message) : Exception(message);

/// <summary>409</summary>
public class ConflictException(string message) : Exception(message);

/// <summary>401: not signed in, or credentials (code, refresh token) are invalid.</summary>
public class UnauthorizedException(string message) : Exception(message);

/// <summary>403: signed in but not allowed.</summary>
public class ForbiddenException(string message) : Exception(message);

/// <summary>429: the caller must wait before retrying.</summary>
public class TooManyRequestsException(string message, TimeSpan retryAfter) : Exception(message)
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

/// <summary>402: a card is needed, was declined, or an earlier trip is unpaid. <see cref="Code"/> tells the app what to show.</summary>
public class PaymentRequiredException(string message, string code) : Exception(message)
{
    public string Code { get; } = code;
}
