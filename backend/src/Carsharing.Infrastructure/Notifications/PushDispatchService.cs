using Carsharing.Application.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Carsharing.Infrastructure.Notifications;

/// <summary>
/// Sends queued notifications to every phone of the user, in batches, and forgets phones the push service
/// says are gone (the app was uninstalled or notifications were turned off for good).
/// </summary>
public class PushDispatchService(
    PushQueue queue,
    IPushGateway gateway,
    IServiceScopeFactory scopes,
    ILogger<PushDispatchService> logger) : BackgroundService
{
    /// <summary>Expo accepts up to 100 messages per request.</summary>
    private const int BatchSize = 100;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (await queue.Reader.WaitToReadAsync(stoppingToken))
        {
            var batch = new List<(Guid UserId, PushMessage Message)>();
            while (batch.Count < BatchSize && queue.Reader.TryRead(out var item)) batch.Add(item);

            try
            {
                await DispatchAsync(batch, stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Sending {Count} push notification(s) failed", batch.Count);
            }
        }
    }

    public async Task DispatchAsync(IReadOnlyList<(Guid UserId, PushMessage Message)> batch, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();

        var userIds = batch.Select(b => b.UserId).Distinct().ToList();
        var tokens = (await db.PushDevices.AsNoTracking()
                .Where(d => userIds.Contains(d.UserId))
                .Select(d => new { d.UserId, d.Token })
                .ToListAsync(ct))
            .ToLookup(d => d.UserId, d => d.Token);

        var tickets = batch
            .SelectMany(b => tokens[b.UserId].Select(token => new PushTicket(token, b.Message)))
            .ToList();
        if (tickets.Count == 0)
        {
            logger.LogDebug("No phones registered for {Count} push notification(s)", batch.Count);
            return;
        }

        var result = await gateway.SendAsync(tickets, ct);
        if (result.DeadTokens.Count == 0) return;

        var dead = result.DeadTokens.ToList();
        var stale = await db.PushDevices.Where(d => dead.Contains(d.Token)).ToListAsync(ct);
        db.PushDevices.RemoveRange(stale);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Forgot {Count} phone(s) that no longer accept notifications", stale.Count);
    }
}
