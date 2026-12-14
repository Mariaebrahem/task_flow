using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Invitations;
using TaskFlow.Services.Notifications.Models;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Teams;

namespace TaskFlow.Services.Notifications;

public sealed class NotificationService : INotificationService
{
    private readonly ApplicationDbContext _dbContext;

    public NotificationService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<NotificationItem>> GetNotificationsAsync(
        string userId,
        int take = 50,
        bool unreadOnly = false)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<NotificationItem>();
        }

        take = Math.Clamp(take, 1, 200);

        var now = DateTime.UtcNow;

        var query = _dbContext.Notifications
            .AsNoTracking()
            .Where(notification =>
                notification.UserId == userId &&
                (notification.ExpiresAt == null ||
                 notification.ExpiresAt > now));

        if (unreadOnly)
        {
            query = query.Where(notification => !notification.IsRead);
        }

        query = ApplyVisibilityFilter(query, userId);

        return await query
            .OrderByDescending(notification => notification.CreatedAt)
            .Take(take)
            .Select(notification => new NotificationItem(
                notification.Id,
                notification.Type,
                notification.Title,
                notification.Message,
                notification.RelatedEntityType,
                notification.RelatedEntityId,
                notification.ActionUrl,
                notification.IsRead,
                notification.CreatedAt,
                notification.ReadAt))
            .ToListAsync();
    }

    public async Task<int> GetUnreadCountAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return 0;
        }

        var now = DateTime.UtcNow;

        return await ApplyVisibilityFilter(
                _dbContext.Notifications
                    .AsNoTracking()
                    .Where(notification =>
                        notification.UserId == userId &&
                        !notification.IsRead &&
                        (notification.ExpiresAt == null ||
                         notification.ExpiresAt > now)),
                userId)
            .CountAsync();
    }

    public async Task<bool> MarkAsReadAsync(
        Guid notificationId,
        string userId)
    {
        if (notificationId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var notification = await _dbContext.Notifications
            .SingleOrDefaultAsync(notification =>
                notification.Id == notificationId &&
                notification.UserId == userId);

        if (notification is null)
        {
            return false;
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();
        }

        return true;
    }

    public async Task<string?> OpenAsync(Guid notificationId, string userId)
    {
        if (notificationId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var notification = await _dbContext.Notifications
            .SingleOrDefaultAsync(notification =>
                notification.Id == notificationId &&
                notification.UserId == userId);

        if (notification is null)
        {
            return null;
        }

        // A stale notification must not send the user to a private resource
        // they can no longer open.
        if (!await CanOpenAsync(notification, userId))
        {
            return null;
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            notification.ReadAt = DateTime.UtcNow;

            await _dbContext.SaveChangesAsync();
        }

        return notification.ActionUrl;
    }

    private IQueryable<Data.Entities.Notification> ApplyVisibilityFilter(
        IQueryable<Data.Entities.Notification> notifications,
        string userId)
    {
        var readableTeams = _dbContext.Teams.ReadableBy(userId);
        var readableProjects = _dbContext.Projects.ReadableBy(userId);

        return notifications.Where(notification =>
            notification.RelatedEntityType == null ||
            notification.RelatedEntityId == null ||
            (notification.RelatedEntityType == InvitationEntityTypes.Invitation &&
             _dbContext.WorkspaceInvitations.Any(invitation =>
                 invitation.Id == notification.RelatedEntityId &&
                 invitation.InvitedUserId == userId)) ||
            (notification.RelatedEntityType == ActivityEntityTypes.Workspace &&
             _dbContext.WorkspaceMembers.Any(member =>
                 member.WorkspaceId == notification.RelatedEntityId &&
                 member.UserId == userId &&
                 member.IsActive)) ||
            (notification.RelatedEntityType == ActivityEntityTypes.Team &&
             readableTeams.Any(team => team.Id == notification.RelatedEntityId)) ||
            (notification.RelatedEntityType == ActivityEntityTypes.Project &&
             readableProjects.Any(project => project.Id == notification.RelatedEntityId)) ||
            (notification.RelatedEntityType == ActivityEntityTypes.Board &&
             _dbContext.Boards.Any(board =>
                 board.Id == notification.RelatedEntityId &&
                 readableProjects.Any(project => project.Id == board.ProjectId))) ||
            (notification.RelatedEntityType == ActivityEntityTypes.Task &&
             _dbContext.Tasks.Any(task =>
                 task.Id == notification.RelatedEntityId &&
                 readableProjects.Any(project => project.Id == task.BoardColumn.Board.ProjectId))) ||
            (notification.RelatedEntityType == ActivityEntityTypes.Column &&
             _dbContext.BoardColumns.Any(column =>
                 column.Id == notification.RelatedEntityId &&
                 readableProjects.Any(project => project.Id == column.Board.ProjectId))));
    }

    private async Task<bool> CanOpenAsync(
        Data.Entities.Notification notification,
        string userId)
    {
        if (notification.RelatedEntityType == null ||
            notification.RelatedEntityId == null)
        {
            return true;
        }

        return await ApplyVisibilityFilter(
                _dbContext.Notifications
                    .AsNoTracking()
                    .Where(item => item.Id == notification.Id),
                userId)
            .AnyAsync();
    }

    public async Task<int> MarkAllAsReadAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return 0;
        }

        var now = DateTime.UtcNow;

        return await _dbContext.Notifications
            .Where(notification =>
                notification.UserId == userId &&
                !notification.IsRead &&
                (notification.ExpiresAt == null ||
                 notification.ExpiresAt > now))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(notification => notification.IsRead, true)
                .SetProperty(notification => notification.ReadAt, (DateTime?)now));
    }

    public async Task<bool> DeleteAsync(
        Guid notificationId,
        string userId)
    {
        if (notificationId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var notification = await _dbContext.Notifications
            .SingleOrDefaultAsync(notification =>
                notification.Id == notificationId &&
                notification.UserId == userId);

        if (notification is null)
        {
            return false;
        }

        _dbContext.Notifications.Remove(notification);

        await _dbContext.SaveChangesAsync();

        return true;
    }
}