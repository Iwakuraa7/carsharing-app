using Carsharing.Application.Common.Exceptions;
using Carsharing.Domain.Common;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace Carsharing.Api.Common;

/// <summary>
/// Maps exceptions to RFC 7807 ProblemDetails so business and validation failures become 4xx, not 500.
/// The mobile app and admin panel show <c>detail</c> (or <c>errors</c>) to the user.
/// </summary>
public class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        var (status, title, errors) = Map(exception);

        if (status >= StatusCodes.Status500InternalServerError)
            logger.LogError(exception, "Unhandled exception");
        else
            logger.LogInformation("Handled {ExceptionType}: {Message}", exception.GetType().Name, exception.Message);

        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = status >= StatusCodes.Status500InternalServerError ? null : exception.Message
        };
        if (errors is not null) problem.Extensions["errors"] = errors;

        if (exception is PaymentRequiredException paymentRequired)
            problem.Extensions["code"] = paymentRequired.Code;

        if (exception is TooManyRequestsException tooMany)
        {
            var seconds = (int)Math.Ceiling(tooMany.RetryAfter.TotalSeconds);
            httpContext.Response.Headers.RetryAfter = seconds.ToString();
            problem.Extensions["retryAfterSeconds"] = seconds;
        }

        httpContext.Response.StatusCode = status;
        await httpContext.Response.WriteAsJsonAsync(problem, ct);
        return true;
    }

    private static (int Status, string Title, IDictionary<string, string[]>? Errors) Map(Exception exception) =>
        exception switch
        {
            ValidationException validation => (StatusCodes.Status400BadRequest, "Validation failed",
                validation.Errors
                    .GroupBy(e => e.PropertyName)
                    .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray())),
            DomainException => (StatusCodes.Status400BadRequest, "Request not allowed", null),
            UnauthorizedException => (StatusCodes.Status401Unauthorized, "Unauthorized", null),
            PaymentRequiredException => (StatusCodes.Status402PaymentRequired, "Payment required", null),
            ForbiddenException => (StatusCodes.Status403Forbidden, "Forbidden", null),
            NotFoundException => (StatusCodes.Status404NotFound, "Not found", null),
            ConflictException => (StatusCodes.Status409Conflict, "Conflict", null),
            TooManyRequestsException => (StatusCodes.Status429TooManyRequests, "Too many requests", null),
            _ => (StatusCodes.Status500InternalServerError, "An unexpected error occurred", null)
        };
}
