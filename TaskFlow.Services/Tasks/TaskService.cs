using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Notifications;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Tasks.Models;
using TaskEntity = TaskFlow.Data.Entities.Task;

namespace TaskFlow.Services.Tasks;

public sealed class TaskService : ITaskService
{
    private readonly ApplicationDbContext _dbContext;

    public TaskService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    // ---------------------------------------------------------
    // Authorization helpers
    //
    // The rules themselves live in ProjectAccess, so every service
    // applies the same definition of read, write and manage.
    // ---------------------------------------------------------

    private IQueryable<Project> GetAccessibleProjects(string userId)
    {
        return _dbContext.Projects.ReadableBy(userId);
    }

    private IQueryable<Project> GetWritableProjects(string userId)
    {
        return _dbContext.Projects.WritableBy(userId);
    }

    private IQueryable<Project> GetManageableProjects(string userId)
    {
        return _dbContext.Projects.ManageableBy(userId);
    }

    private async Task<bool> CanAccessColumnAsync(
        Guid columnId,
        string userId)
    {
        return await _dbContext.BoardColumns
            .AnyAsync(column =>
                column.Id == columnId &&
                !column.Board.IsArchived &&
                GetAccessibleProjects(userId)
                    .Any(project => project.Id == column.Board.ProjectId));
    }

    private async Task<bool> CanWriteColumnAsync(
        Guid columnId,
        string userId)
    {
        return await _dbContext.BoardColumns
            .AnyAsync(column =>
                column.Id == columnId &&
                !column.Board.IsArchived &&
                GetWritableProjects(userId)
                    .Any(project => project.Id == column.Board.ProjectId));
    }

    // What the user may do in a project. Manage implies write and write
    // implies read, so the checks stop as soon as the answer is known.
    private readonly record struct ProjectPermissions(
        bool CanRead,
        bool CanWrite,
        bool CanManage);

    private async Task<ProjectPermissions> GetProjectPermissionsAsync(
        Guid projectId,
        string userId)
    {
        if (await GetManageableProjects(userId)
                .AnyAsync(project => project.Id == projectId))
        {
            return new ProjectPermissions(true, true, true);
        }

        if (await GetWritableProjects(userId)
                .AnyAsync(project => project.Id == projectId))
        {
            return new ProjectPermissions(true, true, false);
        }

        var canRead = await GetAccessibleProjects(userId)
            .AnyAsync(project => project.Id == projectId);

        return new ProjectPermissions(canRead, false, false);
    }

    // A task can be edited, archived or deleted by anyone who manages the
    // project, or by its creator while that person can still contribute.
    // A Viewer therefore cannot change even a task they created earlier.
    // This is the only place that rule is written down: the checks that
    // enforce it and the CanEdit flags shown in the UI both use it.
    private static bool CanEditTask(
        ProjectPermissions permissions,
        string createdByUserId,
        string userId)
    {
        return permissions.CanManage ||
            (permissions.CanWrite && createdByUserId == userId);
    }

    private async Task<bool> CanEditTaskAsync(
        TaskEntity task,
        string userId)
    {
        var permissions = await GetProjectPermissionsAsync(
            task.BoardColumn.Board.ProjectId,
            userId);

        return CanEditTask(permissions, task.CreatedByUserId, userId);
    }

    // ---------------------------------------------------------
    // Get tasks
    // ---------------------------------------------------------

    public async Task<IReadOnlyList<TaskListItem>> GetTasksAsync(
        Guid boardColumnId,
        string userId)
    {
        if (boardColumnId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<TaskListItem>();
        }

        var projectId = await _dbContext.BoardColumns
            .Where(column =>
                column.Id == boardColumnId &&
                !column.Board.IsArchived)
            .Select(column => (Guid?)column.Board.ProjectId)
            .SingleOrDefaultAsync();

        if (projectId is null)
        {
            return Array.Empty<TaskListItem>();
        }

        var permissions = await GetProjectPermissionsAsync(
            projectId.Value,
            userId);

        if (!permissions.CanRead)
        {
            return Array.Empty<TaskListItem>();
        }

        var items = await _dbContext.Tasks
            .AsNoTracking()
            .Where(task =>
                task.BoardColumnId == boardColumnId &&
                !task.IsArchived)
            .OrderBy(task => task.Position)
            .Select(task => new TaskListItem
            {
                Id = task.Id,
                BoardColumnId = task.BoardColumnId,
                Title = task.Title,
                Description = task.Description,
                Priority = task.Priority,
                StartDate = task.StartDate,
                DueDate = task.DueDate,
                EstimatedMinutes = task.EstimatedMinutes,
                RowVersion = task.RowVersion,
                ChecklistTotal = task.ChecklistItems.Count,
                ChecklistDone = task.ChecklistItems.Count(item => item.IsCompleted),
                SubtasksCount = task.Subtasks.Count,
                SubtasksDone = task.Subtasks.Count(subtask => subtask.IsCompleted),
                CommentsCount = task.Comments.Count(comment => !comment.IsDeleted),
                Labels = task.TaskLabels.Select(taskLabel => new TaskLabelListItem
                {
                    Name = taskLabel.Label.Name,
                    Color = taskLabel.Label.Color
                }).ToList(),
                Position = task.Position,
                IsCompleted = task.BoardColumn.IsCompleted,
                IsArchived = task.IsArchived,
                CreatedByUserId = task.CreatedByUserId
            })
            .ToListAsync();

        foreach (var item in items)
        {
            item.CanEdit = CanEditTask(
                permissions,
                item.CreatedByUserId,
                userId);
        }

        return items;
    }

    // ---------------------------------------------------------
    // Get task details
    // ---------------------------------------------------------

    public async Task<TaskDetails?> GetTaskAsync(
        Guid taskId,
        Guid? expectedBoardColumnId,
        string userId)
    {
        if (taskId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var query = _dbContext.Tasks
            .AsNoTracking()
            .Where(task =>
                task.Id == taskId &&
                !task.IsArchived &&
                !task.BoardColumn.Board.IsArchived &&
                GetAccessibleProjects(userId)
                    .Any(project =>
                        project.Id == task.BoardColumn.Board.ProjectId));

        if (expectedBoardColumnId.HasValue)
        {
            query = query.Where(task =>
                task.BoardColumnId == expectedBoardColumnId.Value);
        }

        var details = await query
            .Select(task => new TaskDetails
            {
                Id = task.Id,
                BoardColumnId = task.BoardColumnId,
                BoardId = task.BoardColumn.BoardId,
                ProjectId = task.BoardColumn.Board.ProjectId,
                CreatedByUserId = task.CreatedByUserId,
                Title = task.Title,
                Description = task.Description,
                Priority = task.Priority,
                StartDate = task.StartDate,
                DueDate = task.DueDate,
                EstimatedMinutes = task.EstimatedMinutes,
                Position = task.Position,
                CreatedAt = task.CreatedAt,
                UpdatedAt = task.UpdatedAt,
                CompletedAt = task.CompletedAt,
                IsArchived = task.IsArchived,
                ColumnName = task.BoardColumn.Name,
                IsCompleted = task.BoardColumn.IsCompleted,
                RowVersion = task.RowVersion
            })
            .SingleOrDefaultAsync();

        if (details is null)
        {
            return null;
        }

        var permissions = await GetProjectPermissionsAsync(
            details.ProjectId,
            userId);

        details.CanEdit = CanEditTask(
            permissions,
            details.CreatedByUserId,
            userId);

        return details;
    }

    // ---------------------------------------------------------
    // Can the user add tasks to a column?
    // ---------------------------------------------------------

    public async Task<bool> CanCreateTasksAsync(
        Guid boardColumnId,
        string userId)
    {
        if (boardColumnId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        return await CanWriteColumnAsync(boardColumnId, userId);
    }

    // ---------------------------------------------------------
    // Where does a column sit?
    // ---------------------------------------------------------

    public async Task<TaskColumnContext?> GetColumnContextAsync(
        Guid boardColumnId,
        string userId)
    {
        if (boardColumnId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var context = await _dbContext.BoardColumns
            .AsNoTracking()
            .Where(column =>
                column.Id == boardColumnId &&
                !column.Board.IsArchived)
            .Select(column => new TaskColumnContext
            {
                ProjectId = column.Board.ProjectId,
                BoardId = column.BoardId,
                BoardName = column.Board.Name,
                ColumnName = column.Name
            })
            .SingleOrDefaultAsync();

        if (context is null)
        {
            return null;
        }

        var permissions = await GetProjectPermissionsAsync(
            context.ProjectId,
            userId);

        return permissions.CanRead ? context : null;
    }

    // ---------------------------------------------------------
    // Create task
    // ---------------------------------------------------------

    public async Task<TaskCreationResult> CreateTaskAsync(
        Guid boardColumnId,
        string userId,
        string title,
        string? description,
        TaskPriority priority,
        DateTime? startDate,
        DateTime? dueDate,
        int? estimatedMinutes)
    {
        if (boardColumnId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return TaskCreationResult.Failure(
                "A valid column and authenticated user are required.");
        }

        var validationError = ValidateTaskInput(
            title,
            description,
            priority,
            startDate,
            dueDate,
            estimatedMinutes,
            out var trimmedTitle,
            out var normalizedDescription);

        if (validationError is not null)
        {
            return TaskCreationResult.Failure(validationError);
        }

        if (!await CanAccessColumnAsync(boardColumnId, userId))
        {
            return TaskCreationResult.Failure(
                "The column could not be found or you do not have access to it.");
        }

        if (!await CanWriteColumnAsync(boardColumnId, userId))
        {
            return TaskCreationResult.Failure(
                "You have view-only access to this project, so you cannot add tasks to it.");
        }

        var activityScope = await _dbContext.BoardColumns
            .AsNoTracking()
            .Where(column => column.Id == boardColumnId)
            .Select(column => new
            {
                WorkspaceId = column.Board.Project.Team.WorkspaceId,
                ProjectId = column.Board.ProjectId
            })
            .SingleOrDefaultAsync();

        if (activityScope is null)
        {
            return TaskCreationResult.Failure(
                "The column could not be found or you do not have access to it.");
        }

        var nextPosition = await _dbContext.Tasks
            .Where(task => task.BoardColumnId == boardColumnId)
            .Select(task => (int?)task.Position)
            .MaxAsync() ?? -1;

        var now = DateTime.UtcNow;

        var task = new TaskEntity
        {
            BoardColumnId = boardColumnId,
            CreatedByUserId = userId,
            Title = trimmedTitle,
            Description = normalizedDescription,
            Priority = priority,
            StartDate = startDate,
            DueDate = dueDate,
            EstimatedMinutes = estimatedMinutes,
            Position = nextPosition + 1,
            CreatedAt = now,
            IsArchived = false
        };

        _dbContext.Tasks.Add(task);

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: activityScope.WorkspaceId,
            projectId: activityScope.ProjectId,
            entityType: ActivityEntityTypes.Task,
            entityId: task.Id,
            actionType: ActivityActionType.Created,
            description: $"Task \"{task.Title}\" was created.");

        try
        {
            await _dbContext.SaveChangesAsync();

            return TaskCreationResult.Success(task.Id);
        }
        catch (DbUpdateException)
        {
            return TaskCreationResult.Failure(
                "The task could not be created. Please try again.");
        }
    }

    // ---------------------------------------------------------
    // Update task
    // ---------------------------------------------------------

    public async Task<TaskUpdateResult> UpdateTaskAsync(
        Guid taskId,
        string userId,
        string title,
        string? description,
        TaskPriority priority,
        DateTime? startDate,
        DateTime? dueDate,
        int? estimatedMinutes,
        byte[]? rowVersion = null)
    {
        if (taskId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return TaskUpdateResult.NotFound();
        }

        var task = await _dbContext.Tasks
           .Include(task => task.BoardColumn)
               .ThenInclude(column => column.Board)
                   .ThenInclude(board => board.Project)
                       .ThenInclude(project => project.Team)
           .Include(task => task.Assignees)
           .SingleOrDefaultAsync(task =>
               task.Id == taskId &&
               !task.IsArchived &&
               !task.BoardColumn.Board.IsArchived);

        if (task is null)
        {
            return TaskUpdateResult.NotFound();
        }

        // A task the user cannot read is reported as not found, so its
        // existence is not revealed to people outside the project.
        var projectId = task.BoardColumn.Board.ProjectId;
        var workspaceId = task.BoardColumn.Board.Project.Team.WorkspaceId;

        if (!await GetAccessibleProjects(userId)
                .AnyAsync(project => project.Id == projectId))
        {
            return TaskUpdateResult.NotFound();
        }

        if (!await CanEditTaskAsync(task, userId))
        {
            return TaskUpdateResult.Forbidden(
                "You do not have permission to edit this task.");
        }

        var validationError = ValidateTaskInput(
            title,
            description,
            priority,
            startDate,
            dueDate,
            estimatedMinutes,
            out var trimmedTitle,
            out var normalizedDescription);

        if (validationError is not null)
        {
            return TaskUpdateResult.Invalid(validationError);
        }

        if (rowVersion is { Length: > 0 })
        {
            _dbContext.Entry(task).Property(t => t.RowVersion).OriginalValue = rowVersion;
        }

        var previousTitle = task.Title;
        var previousDescription = task.Description;
        var previousPriority = task.Priority;
        var previousDueDate = task.DueDate;

        task.Title = trimmedTitle;
        task.Description = normalizedDescription;
        task.Priority = priority;
        task.StartDate = startDate;
        task.DueDate = dueDate;
        task.EstimatedMinutes = estimatedMinutes;
        task.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: workspaceId,
            projectId: projectId,
            entityType: ActivityEntityTypes.Task,
            entityId: task.Id,
            actionType: ActivityActionType.Updated,
            description: $"Task \"{task.Title}\" was updated.");

        var changedFields = new List<string>();

        if (!string.Equals(
                previousTitle,
                trimmedTitle,
                StringComparison.Ordinal))
        {
            changedFields.Add("title");
        }

        if (!string.Equals(
                previousDescription,
                normalizedDescription,
                StringComparison.Ordinal))
        {
            changedFields.Add("description");
        }

        if (previousPriority != priority)
        {
            changedFields.Add("priority");
        }

        if (previousDueDate?.Date != dueDate?.Date)
        {
            changedFields.Add("due date");
        }

        // Only changes a reader would care about reach the assignees.
        // Start date and estimate changes are intentionally silent.
        if (changedFields.Count > 0)
        {
            var recipients = NotificationRecipients.Excluding(
                task.Assignees
                    .Select(assignee => assignee.UserId)
                    .Append(task.CreatedByUserId),
                userId);

            if (recipients.Count > 0)
            {
                var actorName = await NotificationRecipients.DisplayNameAsync(
                    _dbContext,
                    userId);

                var message = BuildTaskUpdateMessage(
                    actorName,
                    previousTitle,
                    trimmedTitle,
                    previousPriority,
                    priority,
                    dueDate,
                    changedFields);

                foreach (var recipientId in recipients)
                {
                    _dbContext.AddNotification(
                        userId: recipientId,
                        type: NotificationType.TaskUpdate,
                        title: "Task updated",
                        message: message,
                        relatedEntityType: ActivityEntityTypes.Task,
                        relatedEntityId: task.Id,
                        actionUrl: $"/Task/Details/{task.Id}");
                }
            }
        }

        // A new due date starts a fresh reminder cycle. Clear the previous
        // reminders for this task so the worker can deliver them again.
        if (previousDueDate?.Date != dueDate?.Date)
        {
            await _dbContext.Notifications
                .Where(notification =>
                    notification.RelatedEntityId == task.Id &&
                    (notification.Type == NotificationType.TaskDueSoon ||
                     notification.Type == NotificationType.TaskOverdue))
                .ExecuteDeleteAsync();
        }

        try
        {
            await _dbContext.SaveChangesAsync();
            return TaskUpdateResult.Success();
        }
        catch (DbUpdateConcurrencyException)
        {
            return TaskUpdateResult.Failed(
                "This task was modified by another user while you were editing it. Please refresh the page and try again.");
        }
        catch (DbUpdateException)
        {
            return TaskUpdateResult.Failed(
                "The task could not be saved. Please try again.");
        }
    }

    // Builds one readable sentence for the fields that changed, instead of
    // sending one notification per field.
    private static string BuildTaskUpdateMessage(
        string actorName,
        string previousTitle,
        string newTitle,
        TaskPriority previousPriority,
        TaskPriority newPriority,
        DateTime? newDueDate,
        IReadOnlyList<string> changedFields)
    {
        if (changedFields.Count == 1)
        {
            switch (changedFields[0])
            {
                case "priority":
                    return $"{actorName} changed the priority of \"{newTitle}\" from {previousPriority} to {newPriority}.";

                case "due date":
                    return newDueDate.HasValue
                        ? $"{actorName} changed the due date of \"{newTitle}\" to {newDueDate.Value:MMM d, yyyy}."
                        : $"{actorName} removed the due date from \"{newTitle}\".";

                case "title":
                    return $"{actorName} renamed task \"{previousTitle}\" to \"{newTitle}\".";
            }
        }

        return $"{actorName} updated the {string.Join(", ", changedFields)} of task \"{newTitle}\".";
    }

    // ---------------------------------------------------------
    // Archive task
    // ---------------------------------------------------------

    public async Task<bool> ArchiveTaskAsync(
        Guid taskId,
        string userId)
    {
        if (taskId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var task = await _dbContext.Tasks
            .Include(task => task.BoardColumn)
                .ThenInclude(column => column.Board)
                    .ThenInclude(board => board.Project)
                        .ThenInclude(project => project.Team)
            .Include(task => task.Assignees)
            .SingleOrDefaultAsync(task =>
                task.Id == taskId &&
                !task.IsArchived &&
                !task.BoardColumn.Board.IsArchived);

        if (task is null ||
            !await CanEditTaskAsync(task, userId))
        {
            return false;
        }

        var projectId = task.BoardColumn.Board.ProjectId;
        var workspaceId = task.BoardColumn.Board.Project.Team.WorkspaceId;

        task.IsArchived = true;
        task.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: workspaceId,
            projectId: projectId,
            entityType: ActivityEntityTypes.Task,
            entityId: task.Id,
            actionType: ActivityActionType.Archived,
            description: $"Task \"{task.Title}\" was archived.");

        var archiveRecipients = NotificationRecipients.Excluding(
            task.Assignees
                .Select(assignee => assignee.UserId)
                .Append(task.CreatedByUserId),
            userId);

        if (archiveRecipients.Count > 0)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext,
                userId);

            foreach (var recipientId in archiveRecipients)
            {
                _dbContext.AddNotification(
                    userId: recipientId,
                    type: NotificationType.TaskArchived,
                    title: "Task archived",
                    message: $"{actorName} archived task \"{task.Title}\".",
                    relatedEntityType: ActivityEntityTypes.Task,
                    relatedEntityId: task.Id,
                    actionUrl: $"/Board/ArchivedTasks?boardId={task.BoardColumn.BoardId}");
            }
        }

        try
        {
            await _dbContext.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    public async Task<IReadOnlyList<ArchivedTaskItem>> GetArchivedTasksAsync(
        Guid boardId,
        Guid? boardColumnId,
        string userId)
    {
        if (boardId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ArchivedTaskItem>();
        }

        var projectId = await _dbContext.Boards
            .Where(board => board.Id == boardId && !board.IsArchived)
            .Select(board => (Guid?)board.ProjectId)
            .SingleOrDefaultAsync();

        if (projectId is null)
        {
            return Array.Empty<ArchivedTaskItem>();
        }

        var permissions = await GetProjectPermissionsAsync(
            projectId.Value,
            userId);

        if (!permissions.CanRead)
        {
            return Array.Empty<ArchivedTaskItem>();
        }

        var query = _dbContext.Tasks
            .AsNoTracking()
            .Where(task =>
                task.IsArchived &&
                task.BoardColumn.BoardId == boardId &&
                !task.BoardColumn.Board.IsArchived);

        if (boardColumnId.HasValue)
        {
            query = query.Where(
                task => task.BoardColumnId == boardColumnId.Value);
        }

        var items = await query
            .OrderBy(task => task.BoardColumn.Position)
            .ThenBy(task => task.Title)
            .Select(task => new ArchivedTaskItem
            {
                Id = task.Id,
                BoardColumnId = task.BoardColumnId,
                ColumnName = task.BoardColumn.Name,
                Title = task.Title,
                Priority = task.Priority,
                ArchivedAt = task.UpdatedAt,
                CreatedByUserId = task.CreatedByUserId
            })
            .ToListAsync();

        foreach (var item in items)
        {
            item.CanRestore = CanEditTask(
                permissions,
                item.CreatedByUserId,
                userId);
        }

        return items;
    }

    public async Task<bool> UnarchiveTaskAsync(
        Guid taskId,
        string userId)
    {
        if (taskId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var task = await _dbContext.Tasks
            .Include(task => task.BoardColumn)
                .ThenInclude(column => column.Board)
                    .ThenInclude(board => board.Project)
                        .ThenInclude(project => project.Team)
            .Include(task => task.Assignees)
            .SingleOrDefaultAsync(task =>
                task.Id == taskId &&
                task.IsArchived &&
                !task.BoardColumn.Board.IsArchived);

        if (task is null ||
            !await CanEditTaskAsync(task, userId))
        {
            return false;
        }

        var projectId = task.BoardColumn.Board.ProjectId;
        var workspaceId = task.BoardColumn.Board.Project.Team.WorkspaceId;

        // Positions are unique per column including archived tasks, so the
        // stored position is still free and the task reappears where it was.
        task.IsArchived = false;
        task.UpdatedAt = DateTime.UtcNow;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: workspaceId,
            projectId: projectId,
            entityType: ActivityEntityTypes.Task,
            entityId: task.Id,
            actionType: ActivityActionType.Restored,
            description: $"Task \"{task.Title}\" was restored.");

        var restoreRecipients = NotificationRecipients.Excluding(
            task.Assignees
                .Select(assignee => assignee.UserId)
                .Append(task.CreatedByUserId),
            userId);

        if (restoreRecipients.Count > 0)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _dbContext,
                userId);

            foreach (var recipientId in restoreRecipients)
            {
                _dbContext.AddNotification(
                    userId: recipientId,
                    type: NotificationType.TaskRestored,
                    title: "Task restored",
                    message: $"{actorName} restored task \"{task.Title}\".",
                    relatedEntityType: ActivityEntityTypes.Task,
                    relatedEntityId: task.Id,
                    actionUrl: $"/Task/Details/{task.Id}");
            }
        }

        try
        {
            await _dbContext.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    // ---------------------------------------------------------
    // Delete task
    // ---------------------------------------------------------

    public async Task<bool> DeleteTaskAsync(
        Guid taskId,
        string userId)
    {
        if (taskId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return false;
        }

        var task = await _dbContext.Tasks
            .Include(task => task.BoardColumn)
                .ThenInclude(column => column.Board)
                    .ThenInclude(board => board.Project)
                        .ThenInclude(project => project.Team)
            .SingleOrDefaultAsync(task =>
                task.Id == taskId);

        if (task is null ||
            !await CanEditTaskAsync(task, userId))
        {
            return false;
        }

        var projectId = task.BoardColumn.Board.ProjectId;
        var workspaceId = task.BoardColumn.Board.Project.Team.WorkspaceId;

        _dbContext.LogActivity(
            actorUserId: userId,
            workspaceId: workspaceId,
            projectId: projectId,
            entityType: ActivityEntityTypes.Task,
            entityId: task.Id,
            actionType: ActivityActionType.Deleted,
            description: $"Task \"{task.Title}\" was deleted.");

        _dbContext.Tasks.Remove(task);

        try
        {
            await _dbContext.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    // ---------------------------------------------------------
    // Validation
    // ---------------------------------------------------------

    private static string? ValidateTaskInput(
        string? title,
        string? description,
        TaskPriority priority,
        DateTime? startDate,
        DateTime? dueDate,
        int? estimatedMinutes,
        out string trimmedTitle,
        out string? normalizedDescription)
    {
        trimmedTitle = title?.Trim() ?? string.Empty;

        normalizedDescription =
            string.IsNullOrWhiteSpace(description)
                ? null
                : description.Trim();

        if (trimmedTitle.Length == 0 || trimmedTitle.Length > 200)
            return "Task title must be between 1 and 200 characters.";

        if (normalizedDescription?.Length > 5000)
            return "Task description cannot exceed 5000 characters.";

        if (startDate.HasValue &&
            dueDate.HasValue &&
            dueDate.Value < startDate.Value)
        {
            return "Due date cannot be earlier than start date.";
        }

        if (estimatedMinutes.HasValue &&
            estimatedMinutes.Value <= 0)
        {
            return "Estimated minutes must be greater than zero.";
        }

        if (!Enum.IsDefined(priority))
            return "Invalid task priority.";

        return null;
    }
}
