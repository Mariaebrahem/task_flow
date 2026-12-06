using TaskFlow.Services.Activity.Models;

namespace TaskFlow.Services.Activity;

public interface IActivityLogService
{
    // Newest first. Only active Owners and Admins of an unarchived
    // workspace may read its activity; everyone else gets an empty list.
    Task<IReadOnlyList<ActivityLogItem>> GetWorkspaceActivityAsync(
        Guid workspaceId,
        string userId,
        int take = 50);

    // Newest first. Only users who can read the project get rows:
    // Workspace Owners/Admins or active project members. The project,
    // its team and its workspace must all be unarchived. Everyone else
    // gets an empty list.
    Task<IReadOnlyList<ActivityLogItem>> GetProjectActivityAsync(
        Guid projectId,
        string userId,
        int take = 50);
}