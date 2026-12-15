namespace Carsharing.Application.Abstractions;

/// <summary>Sends SMS messages. Development uses a logger; a real provider (e.g. Nikita.kg) can replace it.</summary>
public interface ISmsSender
{
    Task SendAsync(string phoneNumber, string message, CancellationToken ct = default);
}
