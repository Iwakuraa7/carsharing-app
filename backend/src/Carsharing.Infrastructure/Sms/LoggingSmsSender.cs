using Carsharing.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Carsharing.Infrastructure.Sms;

/// <summary>Development SMS "provider": writes the message to the backend log instead of sending it.</summary>
public class LoggingSmsSender(ILogger<LoggingSmsSender> logger) : ISmsSender
{
    public Task SendAsync(string phoneNumber, string message, CancellationToken ct = default)
    {
        logger.LogWarning("SMS to {PhoneNumber}: {Message}", phoneNumber, message);
        return Task.CompletedTask;
    }
}
