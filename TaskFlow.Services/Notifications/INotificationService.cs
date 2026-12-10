using TaskFlow.Services.Notifications.Models;

namespace TaskFlow.Services.Notifications;

public interface INotificationService
{
    // Newest first, scoped to the given user. Expired notifications are
    // excluded. Unknown or empty users get an empty list.
    Task<IReadOnlyList<NotificationItem>> GetNotificationsAsync(
        string userId,
        int take = 50,
        bool unreadOnly = false);

    // Unread and unexpired notifications for the user.
    Task<int> GetUnreadCountAsync(string userId);

    // Only the owner may mark a notification read. Returns false when the
    // notification does not exist or belongs to someone else.
    Task<bool> MarkAsReadAsync(Guid notificationId, string userId);

    // Marks the notification read and returns its action URL so the caller
    // can navigate to the related item. Returns null when the notification
    // does not exist or belongs to someone else.
    Task<string?> OpenAsync(Guid notificationId, string userId);

    // Marks every unread, unexpired notification of the user as read and
    // returns the number of rows changed.
    Task<int> MarkAllAsReadAsync(string userId);

    // Only the owner may delete a notification. Returns false when the
    // notification does not exist or belongs to someone else.
    Task<bool> DeleteAsync(Guid notificationId, string userId);
}