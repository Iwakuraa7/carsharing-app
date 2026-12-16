using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Carsharing.Application.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Carsharing.Infrastructure.Notifications;

/// <summary>
/// Expo's push service (https://docs.expo.dev/push-notifications/sending-notifications/): one HTTP call for up to
/// 100 messages, and Expo forwards them to Apple (APNs) and Google (FCM). It answers with a ticket per message;
/// "DeviceNotRegistered" means the token is dead.
/// </summary>
public class ExpoPushGateway(HttpClient http, IOptions<PushSettings> settings, ILogger<ExpoPushGateway> logger)
    : IPushGateway
{
    public const string Endpoint = "https://exp.host/--/api/v2/push/send";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public async Task<PushSendResult> SendAsync(IReadOnlyList<PushTicket> tickets, CancellationToken ct)
    {
        var dead = new List<string>();
        foreach (var chunk in tickets.Chunk(100))
        {
            var messages = chunk.Select(t => new ExpoMessage(t.Token, t.Message.Title, t.Message.Body,
                t.Message.Data, "default", "high", "rentals")).ToList();

            using var request = new HttpRequestMessage(HttpMethod.Post, Endpoint)
            {
                Content = JsonContent.Create(messages, options: Json)
            };
            if (settings.Value.ExpoAccessToken is { Length: > 0 } accessToken)
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await http.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Expo push returned {Status}: {Body}", (int)response.StatusCode,
                    await response.Content.ReadAsStringAsync(ct));
                continue;
            }

            var body = await response.Content.ReadFromJsonAsync<ExpoResponse>(Json, ct);
            var results = body?.Data ?? [];
            for (var i = 0; i < results.Count && i < chunk.Length; i++)
            {
                var ticket = results[i];
                if (ticket.Status == "ok") continue;
                logger.LogWarning("Expo refused a push to {Token}: {Message}",
                    LoggingPushGateway.Mask(chunk[i].Token), ticket.Message);
                if (ticket.Details?.Error == "DeviceNotRegistered") dead.Add(chunk[i].Token);
            }
            logger.LogInformation("Sent {Count} push notification(s) through Expo", chunk.Length);
        }
        return new PushSendResult(dead);
    }

    private record ExpoMessage(string To, string Title, string Body, IReadOnlyDictionary<string, string>? Data,
        string Sound, string Priority, string ChannelId);

    private record ExpoResponse(List<ExpoTicket>? Data);

    private record ExpoTicket(string Status, string? Message, ExpoTicketDetails? Details);

    private record ExpoTicketDetails(string? Error);
}
