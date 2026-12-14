
using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity;
using TaskFlow.Services.Notifications;
using TaskFlow.Services.Projects;
using TaskFlow.Services.Tasks.Assignments.Models;

namespace TaskFlow.Services.Tasks.Assignments;

public class TaskAssignmentService : ITaskAssignmentService
{
    private readonly ApplicationDbContext _context;

    public TaskAssignmentService(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<TaskAssignmentDetails?> GetAssignmentDetailsAsync(
        Guid taskId,
        string userId)
    {
        var task = await _context.Tasks
            .Include(t => t.BoardColumn)
                .ThenInclude(c => c.Board)
                    .ThenInclude(b => b.Project)
                        .ThenInclude(p => p.Team)
                            .ThenInclude(team => team.Workspace)
            .Include(t => t.Assignees)
            .FirstOrDefaultAsync(t =>
                t.Id == taskId &&
                !t.IsArchived &&
                !t.BoardColumn.Board.IsArchived &&
                !t.BoardColumn.Board.Project.IsArchived &&
                !t.BoardColumn.Board.Project.Team.IsArchived &&
                !t.BoardColumn.Board.Project.Team.Workspace.IsArchived);

        if (task == null)
            return null;

        var project = task.BoardColumn.Board.Project;

        var canAccess = await _context.Projects
            .ReadableBy(userId)
            .AnyAsync(p => p.Id == project.Id);

        if (!canAccess)
            return null;

        var canManage = await _context.Projects
            .ManageableBy(userId)
            .AnyAsync(p => p.Id == project.Id);

        var assignedUserIds = task.Assignees
            .Select(a => a.UserId)
            .ToHashSet();

        var memberRows = await _context.ProjectMembers
            .Where(m =>
                m.ProjectId == project.Id &&
                m.IsActive &&
                m.Role != ProjectRole.Viewer)
            .Select(m => new
            {
                m.UserId,
                m.User.FirstName,
                m.User.LastName,
                m.User.UserName,
                m.User.Email
            })
            .ToListAsync();

        var members = memberRows
            .Select(m => new TaskAssignmentMember
            {
                UserId = m.UserId,
                DisplayName = NotificationRecipients.FormatDisplayName(
                    m.UserId,
                    m.FirstName,
                    m.LastName,
                    m.UserName,
                    m.Email),
                Email = m.Email,
                IsAssigned = assignedUserIds.Contains(m.UserId)
            })
            .OrderBy(m => m.DisplayName)
            .ToList();

        return new TaskAssignmentDetails
        {
            TaskId = task.Id,
            CanManageAssignments = canManage,
            Members = members
        };
    }

    public async Task<BoardAssignmentOptions?> GetBoardAssignmentOptionsAsync(
        Guid boardId,
        string userId)
    {
        if (boardId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var board = await _context.Boards
            .AsNoTracking()
            .Where(item => item.Id == boardId && !item.IsArchived)
            .Select(item => new
            {
                item.Id,
                item.ProjectId
            })
            .SingleOrDefaultAsync();

        if (board is null)
        {
            return null;
        }

        var canRead = await _context.Projects
            .ReadableBy(userId)
            .AnyAsync(project => project.Id == board.ProjectId);

        if (!canRead)
        {
            return null;
        }

        var canManage = await _context.Projects
            .ManageableBy(userId)
            .AnyAsync(project => project.Id == board.ProjectId);

        // Same eligibility rule as the task details form: active project
        // members who are not Viewers.
        var members = await _context.ProjectMembers
            .AsNoTracking()
            .Where(member =>
                member.ProjectId == board.ProjectId &&
                member.IsActive &&
                member.Role != ProjectRole.Viewer)
            .Select(member => new
            {
                member.UserId,
                member.User.FirstName,
                member.User.LastName,
                member.User.UserName,
                member.User.Email
            })
            .ToListAsync();

        var memberItems = members
            .Select(member => new TaskAssignmentMember
            {
                UserId = member.UserId,
                DisplayName = NotificationRecipients.FormatDisplayName(
                    member.UserId,
                    member.FirstName,
                    member.LastName,
                    member.UserName,
                    member.Email),
                Email = member.Email,
                IsAssigned = false
            })
            .OrderBy(member => member.DisplayName)
            .ToList();

        var assigneeRows = await _context.TaskAssignees
            .AsNoTracking()
            .Where(assignee =>
                assignee.Task.BoardColumn.BoardId == board.Id &&
                !assignee.Task.IsArchived)
            .Select(assignee => new
            {
                assignee.TaskId,
                assignee.UserId
            })
            .ToListAsync();

        var assigneesByTask = assigneeRows
            .GroupBy(row => row.TaskId)
            .ToDictionary(
                group => group.Key,
                group => (IReadOnlyList<string>)group
                    .Select(row => row.UserId)
                    .ToList());

        return new BoardAssignmentOptions
        {
            BoardId = board.Id,
            ProjectId = board.ProjectId,
            CanManageAssignments = canManage,
            Members = memberItems,
            AssigneeIdsByTask = assigneesByTask
        };
    }

    public async Task<bool> UpdateAssigneesAsync(
        Guid taskId,
        string userId,
        IReadOnlyCollection<string> assigneeUserIds)
    {
        var task = await _context.Tasks
            .Include(t => t.BoardColumn)
                .ThenInclude(c => c.Board)
                    .ThenInclude(b => b.Project)
                        .ThenInclude(p => p.Team)
                            .ThenInclude(team => team.Workspace)
            .Include(t => t.Assignees)
            .FirstOrDefaultAsync(t =>
                t.Id == taskId &&
                !t.IsArchived &&
                !t.BoardColumn.Board.IsArchived &&
                !t.BoardColumn.Board.Project.IsArchived &&
                !t.BoardColumn.Board.Project.Team.IsArchived &&
                !t.BoardColumn.Board.Project.Team.Workspace.IsArchived);

        if (task == null)
            return false;

        var project = task.BoardColumn.Board.Project;

        var canManage = await _context.Projects
            .ManageableBy(userId)
            .AnyAsync(p => p.Id == project.Id);

        if (!canManage)
            return false;

        var requestedIds = assigneeUserIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct()
            .ToList();

        var eligibleIds = await _context.ProjectMembers
            .Where(m =>
                m.ProjectId == project.Id &&
                m.IsActive &&
                m.Role != ProjectRole.Viewer &&
                requestedIds.Contains(m.UserId))
            .Select(m => m.UserId)
            .ToListAsync();

        if (eligibleIds.Count != requestedIds.Count)
            return false;

        var existingIds = task.Assignees
            .Select(a => a.UserId)
            .ToHashSet();

        var idsToRemove = task.Assignees
            .Where(a => !requestedIds.Contains(a.UserId))
            .ToList();

        _context.TaskAssignees.RemoveRange(idsToRemove);

        var newAssignees = requestedIds
            .Where(id => !existingIds.Contains(id))
            .Select(id => new TaskAssignee
            {
                Id = Guid.NewGuid(),
                TaskId = task.Id,
                UserId = id,
                AssignedAt = DateTime.UtcNow,
                AssignedByUserId = userId
            })
            .ToList();

        await _context.TaskAssignees.AddRangeAsync(newAssignees);

        if (idsToRemove.Count > 0 || newAssignees.Count > 0)
        {
            var actorName = await NotificationRecipients.DisplayNameAsync(
                _context,
                userId);

            var changedUserIds = idsToRemove
                .Select(assignee => assignee.UserId)
                .Concat(newAssignees.Select(assignee => assignee.UserId))
                .Distinct()
                .ToList();

            var changedUsers = await _context.Users
                .AsNoTracking()
                .Where(user => changedUserIds.Contains(user.Id))
                .Select(user => new
                {
                    user.Id,
                    user.FirstName,
                    user.LastName,
                    user.UserName,
                    user.Email
                })
                .ToListAsync();

            var displayNames = changedUsers.ToDictionary(
                user => user.Id,
                user => DisplayName(
                    user.Id,
                    user.FirstName,
                    user.LastName,
                    user.UserName,
                    user.Email));

            foreach (var removed in idsToRemove)
            {
                var name = displayNames.GetValueOrDefault(
                    removed.UserId,
                    removed.UserId);

                _context.LogActivity(
                    actorUserId: userId,
                    workspaceId: project.Team.WorkspaceId,
                    projectId: project.Id,
                    entityType: ActivityEntityTypes.Task,
                    entityId: task.Id,
                    actionType: ActivityActionType.Assigned,
                    description: $"{name} was unassigned from task \"{task.Title}\".",
                    oldValue: name);

                // The person who lost the task is the one who needs to
                // know, never the actor who removed them.
                if (removed.UserId != userId)
                {
                    _context.AddNotification(
                        userId: removed.UserId,
                        type: NotificationType.TaskUnassigned,
                        title: "Task unassigned",
                        message: $"{actorName} removed you from \"{task.Title}\".",
                        relatedEntityType: ActivityEntityTypes.Task,
                        relatedEntityId: task.Id,
                        actionUrl: $"/Task/Details/{task.Id}");
                }
            }

            foreach (var added in newAssignees)
            {
                var name = displayNames.GetValueOrDefault(
                    added.UserId,
                    added.UserId);

                _context.LogActivity(
                    actorUserId: userId,
                    workspaceId: project.Team.WorkspaceId,
                    projectId: project.Id,
                    entityType: ActivityEntityTypes.Task,
                    entityId: task.Id,
                    actionType: ActivityActionType.Assigned,
                    description: $"Task \"{task.Title}\" was assigned to {name}.",
                    newValue: name);

                // Notify only the people who were newly added, never the
                // actor.
                if (added.UserId != userId)
                {
                    _context.AddNotification(
                        userId: added.UserId,
                        type: NotificationType.Assignment,
                        title: "Task assigned",
                        message: $"{actorName} assigned you to \"{task.Title}\".",
                        relatedEntityType: ActivityEntityTypes.Task,
                        relatedEntityId: task.Id,
                        actionUrl: $"/Task/Details/{task.Id}");
                }
            }
        }

        await _context.SaveChangesAsync();

        return true;
    }
    
    // Matches how ActivityLogService names the actor: "First Last", then
    // UserName, then Email, then the raw id as a last resort.
    private static string DisplayName(
        string userId,
        string? firstName,
        string? lastName,
        string? userName,
        string? email)
    {
        var name = $"{firstName} {lastName}".Trim();

        if (name.Length > 0)
        {
            return name;
        }

        if (!string.IsNullOrWhiteSpace(userName))
        {
            return userName;
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            return email;
        }

        return userId;
    }
}
