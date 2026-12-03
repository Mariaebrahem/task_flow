using Microsoft.EntityFrameworkCore;
using TaskFlow.Data.Context;
using TaskFlow.Data.Enums;
using TaskFlow.Services.Activity.Models;
using TaskFlow.Services.Activity.Models;
using TaskFlow.Services.Projects;

namespace TaskFlow.Services.Activity;

public sealed class ActivityLogService : IActivityLogService
{
    private readonly ApplicationDbContext _dbContext;

    public ActivityLogService(ApplicationDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task<IReadOnlyList<ActivityLogItem>> GetWorkspaceActivityAsync(
        Guid workspaceId,
        string userId,
        int take = 50)
    {
        if (workspaceId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ActivityLogItem>();
        }

        take = Math.Clamp(take, 1, 200);

        var canRead = await _dbContext.WorkspaceMembers
            .AnyAsync(member =>
                member.WorkspaceId == workspaceId &&
                member.UserId == userId &&
                member.IsActive &&
                !member.Workspace.IsArchived &&
                (member.Role == WorkspaceRole.Owner ||
                 member.Role == WorkspaceRole.Admin));

        if (!canRead)
        {
            return Array.Empty<ActivityLogItem>();
        }

        var rows = await _dbContext.ActivityLogs
            .AsNoTracking()
            .Where(log => log.WorkspaceId == workspaceId)
            .OrderByDescending(log => log.CreatedAt)
            .Take(take)
            .Select(log => new
            {
                log.Id,
                log.ActionType,
                log.EntityType,
                log.EntityId,
                log.Description,
                log.CreatedAt,
                FirstName = log.User != null ? log.User.FirstName : null,
                LastName = log.User != null ? log.User.LastName : null
            })
            .ToListAsync();

        return rows
            .Select(row => new ActivityLogItem(
                row.Id,
                ActorName(row.FirstName, row.LastName),
                row.ActionType,
                row.EntityType,
                row.EntityId,
                row.Description,
                row.CreatedAt))
            .ToList();
    }

    public async Task<IReadOnlyList<ActivityLogItem>> GetProjectActivityAsync(
        Guid projectId,
        string userId,
        int take = 50)
    {
        if (projectId == Guid.Empty ||
            string.IsNullOrWhiteSpace(userId))
        {
            return Array.Empty<ActivityLogItem>();
        }

        // Same rule as every other project read: Workspace Owner/Admin
        // or an active project member, with the project, team and
        // workspace all unarchived.
        var canRead = await _dbContext.Projects
            .ReadableBy(userId)
            .AnyAsync(project => project.Id == projectId);

        if (!canRead)
        {
            return Array.Empty<ActivityLogItem>();
        }

        take = Math.Clamp(take, 1, 200);

        var rows = await _dbContext.ActivityLogs
            .AsNoTracking()
            .Where(log => log.ProjectId == projectId)
            .OrderByDescending(log => log.CreatedAt)
            .Take(take)
            .Select(log => new
            {
                log.Id,
                log.ActionType,
                log.EntityType,
                log.EntityId,
                log.Description,
                log.CreatedAt,
                FirstName = log.User != null ? log.User.FirstName : null,
                LastName = log.User != null ? log.User.LastName : null
            })
            .ToListAsync();

        return rows
            .Select(row => new ActivityLogItem(
                row.Id,
                ActorName(row.FirstName, row.LastName),
                row.ActionType,
                row.EntityType,
                row.EntityId,
                row.Description,
                row.CreatedAt))
            .ToList();
    }

    private static string ActorName(string? firstName, string? lastName)
    {
        var name = $"{firstName} {lastName}".Trim();

        return name.Length == 0 ? "System" : name;
    }
}