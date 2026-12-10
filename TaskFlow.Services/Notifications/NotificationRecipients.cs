using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Notifications;

// Shared recipient selection and display-name lookups for notification
// producers. Every method returns distinct user ids and never touches the
// change tracker, so notification work does not make the surrounding
// operation heavier than it already is.
internal static class NotificationRecipients
{
    // Removes the actor and blank ids, then de-duplicates. Use this before
    // inserting notifications so one event produces at most one row per
    // user even when the user is both creator and assignee.
    public static IReadOnlyList<string> Excluding(
        IEnumerable<string?> userIds,
        string? excludeUserId)
    {
        return userIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!)
            .Where(id => !string.Equals(
                id,
                excludeUserId,
                StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    // Assignees plus the task creator, in one query.
    public static async Task<IReadOnlyList<string>> TaskAudienceAsync(
        ApplicationDbContext dbContext,
        Guid taskId)
    {
        if (taskId == Guid.Empty)
        {
            return Array.Empty<string>();
        }

        var task = await dbContext.Tasks
            .AsNoTracking()
            .Where(item => item.Id == taskId)
            .Select(item => new
            {
                item.CreatedByUserId,
                AssigneeIds = item.Assignees
                    .Select(assignee => assignee.UserId)
                    .ToList()
            })
            .SingleOrDefaultAsync();

        if (task is null)
        {
            return Array.Empty<string>();
        }

        return Excluding(
            task.AssigneeIds.Append(task.CreatedByUserId),
            excludeUserId: null);
    }

    // Active project members only. Viewers are members and may read the
    // project, so they are included; the caller decides whether the event
    // is worth sending to them.
    public static async Task<IReadOnlyList<string>> ProjectMembersAsync(
        ApplicationDbContext dbContext,
        Guid projectId)
    {
        if (projectId == Guid.Empty)
        {
            return Array.Empty<string>();
        }

        return await dbContext.ProjectMembers
            .AsNoTracking()
            .Where(member =>
                member.ProjectId == projectId &&
                member.IsActive)
            .Select(member => member.UserId)
            .Distinct()
            .ToListAsync();
    }

    public static async Task<IReadOnlyList<string>> WorkspaceMembersAsync(
        ApplicationDbContext dbContext,
        Guid workspaceId)
    {
        if (workspaceId == Guid.Empty)
        {
            return Array.Empty<string>();
        }

        return await dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.WorkspaceId == workspaceId &&
                member.IsActive)
            .Select(member => member.UserId)
            .Distinct()
            .ToListAsync();
    }

    public static async Task<IReadOnlyList<string>> WorkspaceAdminsAsync(
        ApplicationDbContext dbContext,
        Guid workspaceId)
    {
        if (workspaceId == Guid.Empty)
        {
            return Array.Empty<string>();
        }

        return await dbContext.WorkspaceMembers
            .AsNoTracking()
            .Where(member =>
                member.WorkspaceId == workspaceId &&
                member.IsActive &&
                (member.Role == WorkspaceRole.Owner ||
                 member.Role == WorkspaceRole.Admin))
            .Select(member => member.UserId)
            .Distinct()
            .ToListAsync();
    }

    public static async Task<IReadOnlyList<string>> TeamMembersAsync(
        ApplicationDbContext dbContext,
        Guid teamId)
    {
        if (teamId == Guid.Empty)
        {
            return Array.Empty<string>();
        }

        return await dbContext.TeamMembers
            .AsNoTracking()
            .Where(member =>
                member.TeamId == teamId &&
                member.IsActive)
            .Select(member => member.UserId)
            .Distinct()
            .ToListAsync();
    }

    public static async Task<IReadOnlyList<string>> TeamLeadsAsync(
        ApplicationDbContext dbContext,
        Guid teamId)
    {
        if (teamId == Guid.Empty)
        {
            return Array.Empty<string>();
        }

        return await dbContext.TeamMembers
            .AsNoTracking()
            .Where(member =>
                member.TeamId == teamId &&
                member.IsActive &&
                member.Role == TeamRole.Lead)
            .Select(member => member.UserId)
            .Distinct()
            .ToListAsync();
    }

    // One query for every name a producer needs, so messages can include
    // the actor without an N+1 loop.
    public static async Task<Dictionary<string, string>> DisplayNamesAsync(
        ApplicationDbContext dbContext,
        IReadOnlyCollection<string> userIds)
    {
        if (userIds.Count == 0)
        {
            return new Dictionary<string, string>();
        }

        var ids = userIds.ToList();

        var users = await dbContext.Users
            .AsNoTracking()
            .Where(user => ids.Contains(user.Id))
            .Select(user => new
            {
                user.Id,
                user.FirstName,
                user.LastName,
                user.UserName,
                user.Email
            })
            .ToListAsync();

        return users.ToDictionary(
            user => user.Id,
            user => FormatDisplayName(
                user.Id,
                user.FirstName,
                user.LastName,
                user.UserName,
                user.Email));
    }

    public static async Task<string> DisplayNameAsync(
        ApplicationDbContext dbContext,
        string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return "System";
        }

        var names = await DisplayNamesAsync(
            dbContext,
            new[] { userId });

        return names.TryGetValue(userId, out var name)
            ? name
            : "System";
    }

    // Matches TaskAssignmentService and ActivityLogService: "First Last",
    // then UserName, then Email, then the raw id as a last resort.
    internal static string FormatDisplayName(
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
