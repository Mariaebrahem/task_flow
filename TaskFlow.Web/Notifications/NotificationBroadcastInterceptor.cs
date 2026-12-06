using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using TaskFlow.Web.Hubs;
using Notification = TaskFlow.Data.Entities.Notification;

namespace TaskFlow.Web.Notifications;

// Pushes newly added Notification rows to the recipient's open
// connections. Producers keep writing through AddNotification and
// SaveChangesAsync exactly as before.
public sealed class NotificationBroadcastInterceptor : SaveChangesInterceptor
{
    private readonly IHubContext<NotificationHub> _hubContext;

    // Captured before the save and sent only after it succeeds. The
    // interceptor and the DbContext are both scoped, so at most one save
    // is in flight per instance.
    private IReadOnlyList<NotificationPayload>? _pending;

    public NotificationBroadcastInterceptor(
        IHubContext<NotificationHub> hubContext)
    {
        _hubContext = hubContext;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        _pending = Capture(eventData.Context);

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        var pending = _pending;
        _pending = null;

        if (pending is { Count: > 0 })
        {
            foreach (var payload in pending)
            {
                await _hubContext.Clients
                    .User(payload.UserId)
                    .SendAsync(
                        "ReceiveNotification",
                        new
                        {
                            id = payload.Id,
                            type = payload.Type,
                            title = payload.Title,
                            message = payload.Message,
                            actionUrl = payload.ActionUrl
                        },
                        cancellationToken);
            }
        }

        return result;
    }

    public override Task SaveChangesFailedAsync(
        DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        // The save rolled back, so nothing was written and nothing should
        // be pushed. Drop the captured rows.
        _pending = null;

        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private static IReadOnlyList<NotificationPayload>? Capture(
        DbContext? context)
    {
        if (context is null)
        {
            return null;
        }

        var notifications = context.ChangeTracker
            .Entries<Notification>()
            .Where(entry => entry.State == EntityState.Added)
            .Select(entry => entry.Entity)
            .ToList();

        if (notifications.Count == 0)
        {
            return null;
        }

        return notifications
            .Select(notification => new NotificationPayload(
                notification.UserId,
                notification.Id,
                notification.Type.ToString(),
                notification.Title,
                notification.Message,
                notification.ActionUrl))
            .ToList();
    }

    private sealed record NotificationPayload(
        string UserId,
        Guid Id,
        string Type,
        string Title,
        string Message,
        string? ActionUrl);
}
