using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Services.Dashboard.Models;
using TaskFlow.Services.Notifications;
using TaskFlow.Services.Projects;

namespace TaskFlow.Services.Dashboard;

public sealed class DashboardService : IDashboardService
{
    private readonly ApplicationDbContext _dbContext;
    private readonly INotificationService _notificationService;

    public DashboardService(
        ApplicationDbContext dbContext,
        INotificationService notificationService)
    {
        _dbContext = dbContext;
        _notificationService = notificationService;
    }

    public async Task<DashboardSummary> GetSummaryAsync(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return new DashboardSummary(0, 0, 0, 0, 0, 0, 0);
        }

        var today = DateTime.UtcNow.Date;
        var tomorrow = today.AddDays(1);
        var nextWeek = today.AddDays(7);

        // Same visibility rule as every other project read: an unarchived
        // project the user may open, in an unarchived team and workspace.
        var myTasks = _dbContext.Tasks
            .AsNoTracking()
            .Where(task =>
                !task.IsArchived &&
                !task.BoardColumn.Board.IsArchived &&
                _dbContext.Projects
                    .ReadableBy(userId)
                    .Any(project =>
                        project.Id == task.BoardColumn.Board.ProjectId) &&
                task.Assignees.Any(assignee => assignee.UserId == userId));

        var activeProjects = await _dbContext.Projects
            .AsNoTracking()
            .ReadableBy(userId)
            .CountAsync();

        var openTasks = await myTasks
            .CountAsync(task => !task.BoardColumn.IsCompleted);

        var overdueTasks = await myTasks
            .CountAsync(task =>
                !task.BoardColumn.IsCompleted &&
                task.DueDate != null &&
                task.DueDate < today);

        var dueTodayTasks = await myTasks
            .CountAsync(task =>
                !task.BoardColumn.IsCompleted &&
                task.DueDate >= today &&
                task.DueDate < tomorrow);

        var dueThisWeekTasks = await myTasks
            .CountAsync(task =>
                !task.BoardColumn.IsCompleted &&
                task.DueDate >= today &&
                task.DueDate < nextWeek);

        var completedTasks = await myTasks
            .CountAsync(task => task.BoardColumn.IsCompleted);

        var unreadNotifications =
            await _notificationService.GetUnreadCountAsync(userId);

        return new DashboardSummary(
            activeProjects,
            openTasks,
            overdueTasks,
            dueTodayTasks,
            dueThisWeekTasks,
            completedTasks,
            unreadNotifications);
    }

    public async Task<IReadOnlyList<MyTaskItem>> GetMyTasksAsync(
        string userId,
        int take = 20)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<MyTaskItem>();
        }

        take = Math.Clamp(take, 1, 100);

        var today = DateTime.UtcNow.Date;

        return await _dbContext.Tasks
            .AsNoTracking()
            .Where(task =>
                !task.IsArchived &&
                !task.BoardColumn.IsCompleted &&
                !task.BoardColumn.Board.IsArchived &&
                _dbContext.Projects
                    .ReadableBy(userId)
                    .Any(project =>
                        project.Id == task.BoardColumn.Board.ProjectId) &&
                task.Assignees.Any(assignee => assignee.UserId == userId))
            // Tasks without a due date come last, then the nearest due
            // date, then the highest priority.
            .OrderBy(task => task.DueDate == null)
            .ThenBy(task => task.DueDate)
            .ThenByDescending(task => task.Priority)
            .Take(take)
            .Select(task => new MyTaskItem(
                task.Id,
                task.Title,
                task.Priority,
                task.DueDate,
                task.BoardColumn.Board.Project.Name,
                task.BoardColumn.Board.Name,
                task.BoardColumn.Name,
                task.DueDate != null && task.DueDate < today))
            .ToListAsync();
    }

    public async Task<IReadOnlyList<ProjectProgressItem>> GetProjectProgressAsync(
        string userId,
        int take = 12)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ProjectProgressItem>();
        }

        take = Math.Clamp(take, 1, 100);

        var today = DateTime.UtcNow.Date;

        return await _dbContext.Projects
            .AsNoTracking()
            .ReadableBy(userId)
            .Select(project => new ProjectProgressItem
            {
                ProjectId = project.Id,
                ProjectName = project.Name,
                TeamName = project.Team.Name,
                Status = project.Status,

                TotalTasks = project.Boards
                    .Where(board => !board.IsArchived)
                    .SelectMany(board => board.Columns)
                    .SelectMany(column => column.Tasks)
                    .Count(task => !task.IsArchived),

                CompletedTasks = project.Boards
                    .Where(board => !board.IsArchived)
                    .SelectMany(board => board.Columns)
                    .Where(column => column.IsCompleted)
                    .SelectMany(column => column.Tasks)
                    .Count(task => !task.IsArchived),

                OverdueTasks = project.Boards
                    .Where(board => !board.IsArchived)
                    .SelectMany(board => board.Columns)
                    .Where(column => !column.IsCompleted)
                    .SelectMany(column => column.Tasks)
                    .Count(task =>
                        !task.IsArchived &&
                        task.DueDate != null &&
                        task.DueDate < today)
            })
            .OrderBy(item => item.ProjectName)
            .Take(take)
            .ToListAsync();
    }

    public async Task<ProjectReport?> GetProjectReportAsync(
        Guid projectId,
        string userId)
    {
        if (projectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return null;
        }

        var project = await _dbContext.Projects
            .AsNoTracking()
            .ReadableBy(userId)
            .Where(item => item.Id == projectId)
            .Select(item => new
            {
                item.Id,
                item.Name,
                item.Status,
                TeamName = item.Team.Name,
                WorkspaceName = item.Team.Workspace.Name
            })
            .SingleOrDefaultAsync();

        if (project is null)
        {
            return null;
        }

        var today = DateTime.UtcNow.Date;

        var tasks = _dbContext.Tasks
            .AsNoTracking()
            .Where(task =>
                !task.IsArchived &&
                !task.BoardColumn.Board.IsArchived &&
                task.BoardColumn.Board.ProjectId == projectId);

        var totalTasks = await tasks.CountAsync();

        var completedTasks = await tasks
            .CountAsync(task => task.BoardColumn.IsCompleted);

        var overdueTasks = await tasks
            .CountAsync(task =>
                !task.BoardColumn.IsCompleted &&
                task.DueDate != null &&
                task.DueDate < today);

        var columns = await tasks
            .GroupBy(task => new
            {
                BoardName = task.BoardColumn.Board.Name,
                ColumnName = task.BoardColumn.Name,
                task.BoardColumn.IsCompleted
            })
            .Select(group => new ProjectColumnBreakdown(
                group.Key.BoardName,
                group.Key.ColumnName,
                group.Key.IsCompleted,
                group.Count()))
            .ToListAsync();

        columns = columns
            .OrderBy(item => item.BoardName)
            .ThenBy(item => item.ColumnName)
            .ToList();

        var priorities = await tasks
            .GroupBy(task => task.Priority)
            .Select(group => new ProjectPriorityBreakdown(
                group.Key,
                group.Count()))
            .ToListAsync();

        priorities = priorities
            .OrderBy(item => item.Priority)
            .ToList();

        var members = await _dbContext.ProjectMembers
            .AsNoTracking()
            .Where(member =>
                member.ProjectId == projectId &&
                member.IsActive)
            .Select(member => new
            {
                member.UserId,
                member.User.FirstName,
                member.User.LastName,
                member.User.UserName,
                member.User.Email
            })
            .ToListAsync();

        var memberUserIds = members
            .Select(member => member.UserId)
            .ToList();

        var workloads = await _dbContext.TaskAssignees
            .AsNoTracking()
            .Where(assignee =>
                memberUserIds.Contains(assignee.UserId) &&
                !assignee.Task.IsArchived &&
                !assignee.Task.BoardColumn.Board.IsArchived &&
                assignee.Task.BoardColumn.Board.ProjectId == projectId)
            .GroupBy(assignee => assignee.UserId)
            .Select(group => new
            {
                UserId = group.Key,
                OpenTasks = group.Count(assignee =>
                    !assignee.Task.BoardColumn.IsCompleted),
                CompletedTasks = group.Count(assignee =>
                    assignee.Task.BoardColumn.IsCompleted)
            })
            .ToListAsync();

        var workloadByUserId = workloads
            .ToDictionary(item => item.UserId);

        var memberWorkload = members
            .Select(member =>
            {
                workloadByUserId.TryGetValue(member.UserId, out var workload);

                return new ProjectMemberWorkload(
                    BuildDisplayName(
                        member.FirstName,
                        member.LastName,
                        member.UserName,
                        member.Email,
                        member.UserId),
                    workload?.OpenTasks ?? 0,
                    workload?.CompletedTasks ?? 0);
            })
            .OrderByDescending(item => item.OpenTasks)
            .ThenBy(item => item.DisplayName)
            .ToList();

        return new ProjectReport
        {
            ProjectId = project.Id,
            ProjectName = project.Name,
            TeamName = project.TeamName,
            WorkspaceName = project.WorkspaceName,
            Status = project.Status,
            TotalTasks = totalTasks,
            CompletedTasks = completedTasks,
            OverdueTasks = overdueTasks,
            Columns = columns,
            Priorities = priorities,
            Members = memberWorkload
        };
    }

    // Same fallback order used by task assignment activity: full name,
    // then user name, then email, then the raw id.
    private static string BuildDisplayName(
        string? firstName,
        string? lastName,
        string? userName,
        string? email,
        string userId)
    {
        var fullName = $"{firstName} {lastName}".Trim();

        if (!string.IsNullOrWhiteSpace(fullName))
        {
            return fullName;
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