using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;

namespace TaskFlow.Services.Notifications;

// Time-based reminders. They run independently of any user action, so the
// only thing keeping them from repeating is the reminder row already in
// the database: before adding a notification we check whether the same
// stage was already delivered to that person for that item.
public sealed class NotificationReminderService : INotificationReminderService
{
    // Anything due within this window counts as "due soon".
    private static readonly TimeSpan DueSoonWindow = TimeSpan.FromHours(24);

    // Overdue items older than this are not reminded again. Without a lower
    // bound the first run after deploying would flood every inbox with
    // years of old due dates.
    private static readonly TimeSpan OverdueLookback = TimeSpan.FromDays(30);

    private readonly ApplicationDbContext _dbContext;

    public NotificationReminderService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<int> DispatchDueRemindersAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var created = await DispatchTaskRemindersAsync(utcNow, cancellationToken);
        created += await DispatchProjectRemindersAsync(utcNow, cancellationToken);

        if (created > 0)
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }

        return created;
    }

    private async Task<int> DispatchTaskRemindersAsync(
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var dueSoonLimit = utcNow.Add(DueSoonWindow);
        var overdueLimit = utcNow.Subtract(OverdueLookback);

        var candidates = await _dbContext.Tasks
            .AsNoTracking()
            .Where(task =>
                !task.IsArchived &&
                task.CompletedAt == null &&
                task.DueDate != null &&
                task.DueDate <= dueSoonLimit &&
                task.DueDate >= overdueLimit &&
                !task.BoardColumn.Board.IsArchived &&
                !task.BoardColumn.Board.Project.IsArchived)
            .Select(task => new
            {
                task.Id,
                task.Title,
                DueDate = task.DueDate!.Value
            })
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return 0;
        }

        var taskIds = candidates
            .Select(candidate => candidate.Id)
            .ToList();

        // One query for every recipient, so the loop never issues N+1 reads.
        var audienceRows = await _dbContext.Tasks
            .AsNoTracking()
            .Where(task => taskIds.Contains(task.Id))
            .Select(task => new
            {
                task.Id,
                task.CreatedByUserId,
                AssigneeIds = task.Assignees
                    .Select(assignee => assignee.UserId)
                    .ToList()
            })
            .ToListAsync(cancellationToken);

        var audiences = audienceRows.ToDictionary(
            row => row.Id,
            row => NotificationRecipients.Excluding(
                row.AssigneeIds.Append(row.CreatedByUserId),
                excludeUserId: null));

        var delivered = await LoadDeliveredKeysAsync(
            taskIds,
            NotificationType.TaskDueSoon,
            NotificationType.TaskOverdue,
            cancellationToken);

        var created = 0;

        foreach (var task in candidates)
        {
            var isOverdue = task.DueDate < utcNow;
            var type = isOverdue
                ? NotificationType.TaskOverdue
                : NotificationType.TaskDueSoon;

            if (!audiences.TryGetValue(task.Id, out var recipients))
            {
                continue;
            }

            var dueText = task.DueDate.ToString("yyyy-MM-dd");

            var title = isOverdue ? "Task overdue" : "Task due soon";
            var message = isOverdue
                ? $"Task \"{task.Title}\" is overdue (was due {dueText})."
                : $"Task \"{task.Title}\" is due soon ({dueText}).";

            // A due-soon reminder stops showing once the due date passes;
            // the overdue stage takes over at that point.
            DateTime? expiresAt = isOverdue ? null : task.DueDate;

            foreach (var recipientId in recipients)
            {
                if (!delivered.Add((recipientId, type, task.Id)))
                {
                    continue;
                }

                _dbContext.AddNotification(
                    userId: recipientId,
                    type: type,
                    title: title,
                    message: message,
                    relatedEntityType: ActivityEntityTypes.Task,
                    relatedEntityId: task.Id,
                    actionUrl: $"/Task/Details/{task.Id}",
                    expiresAt: expiresAt);

                created++;
            }
        }

        return created;
    }

    private async Task<int> DispatchProjectRemindersAsync(
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var dueSoonLimit = utcNow.Add(DueSoonWindow);
        var overdueLimit = utcNow.Subtract(OverdueLookback);

        var candidates = await _dbContext.Projects
            .AsNoTracking()
            .Where(project =>
                !project.IsArchived &&
                project.EndDate != null &&
                project.EndDate <= dueSoonLimit &&
                project.EndDate >= overdueLimit &&
                project.Status != ProjectStatus.Completed &&
                project.Status != ProjectStatus.Cancelled &&
                !project.Team.IsArchived &&
                !project.Team.Workspace.IsArchived)
            .Select(project => new
            {
                project.Id,
                project.Name,
                EndDate = project.EndDate!.Value
            })
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return 0;
        }

        var projectIds = candidates
            .Select(candidate => candidate.Id)
            .ToList();

        var memberRows = await _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(member =>
                member.IsActive &&
                projectIds.Contains(member.ProjectId))
            .Select(member => new { member.ProjectId, member.UserId })
            .ToListAsync(cancellationToken);

        var audiences = memberRows
            .GroupBy(row => row.ProjectId)
            .ToDictionary(
                group => group.Key,
                group => NotificationRecipients.Excluding(
                    group.Select(row => row.UserId),
                    excludeUserId: null));

        var delivered = await LoadDeliveredKeysAsync(
            projectIds,
            NotificationType.ProjectDueSoon,
            NotificationType.ProjectOverdue,
            cancellationToken);

        var created = 0;

        foreach (var project in candidates)
        {
            var isOverdue = project.EndDate < utcNow;
            var type = isOverdue
                ? NotificationType.ProjectOverdue
                : NotificationType.ProjectDueSoon;

            if (!audiences.TryGetValue(project.Id, out var recipients))
            {
                continue;
            }

            var dueText = project.EndDate.ToString("yyyy-MM-dd");

            var title = isOverdue ? "Project overdue" : "Project due soon";
            var message = isOverdue
                ? $"Project \"{project.Name}\" is overdue (was due {dueText})."
                : $"Project \"{project.Name}\" is due soon ({dueText}).";

            DateTime? expiresAt = isOverdue ? null : project.EndDate;

            foreach (var recipientId in recipients)
            {
                if (!delivered.Add((recipientId, type, project.Id)))
                {
                    continue;
                }

                _dbContext.AddNotification(
                    userId: recipientId,
                    type: type,
                    title: title,
                    message: message,
                    relatedEntityType: ActivityEntityTypes.Project,
                    relatedEntityId: project.Id,
                    actionUrl: $"/Project/Details/{project.Id}",
                    expiresAt: expiresAt);

                created++;
            }
        }

        return created;
    }

    // Loads the (user, type, entity) triples that were already delivered for
    // these items, so a repeated run does not create duplicates.
    private async Task<HashSet<(string UserId, NotificationType Type, Guid EntityId)>>
        LoadDeliveredKeysAsync(
            IReadOnlyCollection<Guid> entityIds,
            NotificationType firstType,
            NotificationType secondType,
            CancellationToken cancellationToken)
    {
        if (entityIds.Count == 0)
        {
            return new HashSet<(string, NotificationType, Guid)>();
        }

        var rows = await _dbContext.Notifications
            .AsNoTracking()
            .Where(notification =>
                notification.RelatedEntityId != null &&
                entityIds.Contains(notification.RelatedEntityId.Value) &&
                (notification.Type == firstType ||
                 notification.Type == secondType))
            .Select(notification => new
            {
                notification.UserId,
                notification.Type,
                EntityId = notification.RelatedEntityId!.Value
            })
            .ToListAsync(cancellationToken);

        return rows
            .Select(row => (row.UserId, row.Type, row.EntityId))
            .ToHashSet();
    }
}
