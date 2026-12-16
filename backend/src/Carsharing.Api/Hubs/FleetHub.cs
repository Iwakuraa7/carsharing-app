using System.Text.Json.Serialization;
using Carsharing.Application.Abstractions;
using Carsharing.Domain.Users;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.JsonWebTokens;

namespace Carsharing.Api.Hubs;

/// <summary>
/// Real-time channel for the apps (events are listed in <c>LiveEvents</c>). Clients only listen; everything
/// they do still goes through the REST API. Each connection joins its user's group, and operators also
/// join the operators group, so the server can address "this customer" or "every admin panel".
/// </summary>
[Authorize]
public class FleetHub : Hub
{
    public const string OperatorsGroup = "operators";

    public static string UserGroup(Guid userId) => $"user:{userId}";

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        if (Guid.TryParse(user?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value, out var userId))
            await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(userId));
        if (user?.IsInRole(nameof(UserRole.Admin)) == true)
            await Groups.AddToGroupAsync(Context.ConnectionId, OperatorsGroup);
        await base.OnConnectedAsync();
    }
}

/// <summary>Sends the application's live events through <see cref="FleetHub"/>.</summary>
public class HubLiveUpdates(IHubContext<FleetHub> hub) : ILiveUpdates
{
    public Task ToUserAsync(Guid userId, string eventName, object message, CancellationToken ct = default) =>
        hub.Clients.Group(FleetHub.UserGroup(userId)).SendAsync(eventName, message, ct);

    public Task ToOperatorsAsync(string eventName, object message, CancellationToken ct = default) =>
        hub.Clients.Group(FleetHub.OperatorsGroup).SendAsync(eventName, message, ct);

    public Task ToEveryoneAsync(string eventName, object message, CancellationToken ct = default) =>
        hub.Clients.All.SendAsync(eventName, message, ct);
}

public static class LiveUpdatesSetup
{
    /// <summary>SignalR, with the same JSON shape as the REST API (enums as strings), and the event sender.</summary>
    public static IServiceCollection AddLiveUpdates(this IServiceCollection services)
    {
        services.AddSignalR()
            .AddJsonProtocol(o => o.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
        services.AddSingleton<ILiveUpdates, HubLiveUpdates>();
        return services;
    }
}
