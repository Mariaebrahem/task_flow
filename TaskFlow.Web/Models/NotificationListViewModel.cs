using TaskFlow.Services.Notifications.Models;

namespace TaskFlow.Web.Models;

public sealed class NotificationListViewModel
{
    public IReadOnlyList<NotificationItem> Items { get; init; }
        = Array.Empty<NotificationItem>();

    // Unread count among the items on this page (max 100).
    public int UnreadCount { get; init; }
}