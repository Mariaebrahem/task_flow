using TaskFlow.Data.Context;
using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Activity;

// Names stored in ActivityLog.EntityType, so they are never mistyped.
public static class ActivityEntityTypes
{
    public const string Workspace = "Workspace";
    public const string Team = "Team";
    public const string Project = "Project";
    public const string Board = "Board";
    public const string Column = "Column";
    public const string Task = "Task";
}

internal static class ActivityLogExtensions
{
    // Adds an activity row to the context WITHOUT saving it. Call it just
    // before the SaveChangesAsync of the operation being logged, so the
    // change and its log are written together in one transaction.
    //
    // projectId is the project the activity belongs to, or null for
    // workspace and team activity. It is deliberately not optional: every
    // caller has to decide, so project feeds never lose events silently.
    public static void LogActivity(
        this ApplicationDbContext dbContext,
        string? actorUserId,
        Guid? workspaceId,
        Guid? projectId,
        string entityType,
        Guid entityId,
        ActivityActionType actionType,
        string? description = null,
        string? oldValue = null,
        string? newValue = null)
    {
        dbContext.ActivityLogs.Add(new ActivityLog
        {
            UserId = actorUserId,
            WorkspaceId = workspaceId,
            ProjectId = projectId,
            EntityType = Truncate(entityType, 100) ?? string.Empty,
            EntityId = entityId,
            ActionType = actionType,
            Description = Truncate(description, 2000),
            OldValue = oldValue,
            NewValue = newValue,
            CreatedAt = DateTime.UtcNow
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