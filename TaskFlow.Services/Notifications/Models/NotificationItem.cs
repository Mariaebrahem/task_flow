using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Notifications.Models;

// One row of the signed-in user's notification list.
public sealed record NotificationItem(
    Guid Id,
    NotificationType Type,
    string Title,
    string Message,
    string? RelatedEntityType,
    Guid? RelatedEntityId,
    string? ActionUrl,
    bool IsRead,
    DateTime CreatedAt,
    DateTime? ReadAt);