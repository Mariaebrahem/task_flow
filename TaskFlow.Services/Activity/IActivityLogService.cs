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
}