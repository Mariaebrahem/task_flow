using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Notifications;

internal static class NotificationExtensions
{
    // Adds a notification row to the context WITHOUT saving it. Call it
    // just before the SaveChangesAsync of the operation that caused it,
    // so the change and its notification are written together.
    //
    // Producers decide who should be notified (never the actor) and
    // whether the event deserves a notification at all.
    public static void AddNotification(
        this ApplicationDbContext dbContext,
        string userId,
        NotificationType type,
        string title,
        string message,
        string? relatedEntityType = null,
        Guid? relatedEntityId = null,
        string? actionUrl = null,
        DateTime? expiresAt = null)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return;
        }

        dbContext.Notifications.Add(new Notification
        {
            UserId = userId,
            Type = type,
            Title = Truncate(title, 200) ?? string.Empty,
            Message = Truncate(message, 2000) ?? string.Empty,
            RelatedEntityType = Truncate(relatedEntityType, 100),
            RelatedEntityId = relatedEntityId,
            ActionUrl = Truncate(actionUrl, 2048),
            IsRead = false,
            CreatedAt = DateTime.UtcNow,
            ExpiresAt = expiresAt
        });
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (value is null || value.Length <= maxLength)
        {
            return value;
        }

        return value[..maxLength];
    }
}