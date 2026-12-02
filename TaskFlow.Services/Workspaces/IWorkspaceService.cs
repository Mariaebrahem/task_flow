using TaskFlow.Data.Enums;
using TaskFlow.Services.Workspaces.Models;

namespace TaskFlow.Services.Workspaces;

public interface IWorkspaceService
{
    Task<IReadOnlyList<WorkspaceListItem>> GetUserWorkspacesAsync(string userId);

    Task<WorkspaceDetails?> GetWorkspaceAsync(Guid workspaceId, string userId);

    Task<WorkspaceCreationResult> CreateWorkspaceAsync(
        string userId,
        string name,
        string? description);

    // The workspace's members. Every active member can see the active ones;
    // Owners and Admins also see people who were deactivated.
    Task<IReadOnlyList<WorkspaceMemberItem>> GetWorkspaceMembersAsync(
        Guid workspaceId,
        string userId);

    Task<bool> CanManageWorkspaceMembersAsync(
        Guid workspaceId,
        string userId);

    // Adds a registered user by email, or reactivates a deactivated member.
    Task<WorkspaceMemberOperationResult> AddWorkspaceMemberAsync(
        Guid workspaceId,
        string actorUserId,
        string email,
        WorkspaceRole role);

    Task<WorkspaceMemberOperationResult> UpdateWorkspaceMemberRoleAsync(
        Guid workspaceId,
        Guid membershipId,
        string actorUserId,
        WorkspaceRole role);

    Task<WorkspaceMemberOperationResult> DeactivateWorkspaceMemberAsync(
        Guid workspaceId,
        Guid membershipId,
        string actorUserId);


    // Edit, archive and restore the workspace itself. Edit is for Owners and
    // Admins; archive and restore are for the Owner (WorkspaceManagementRules).
    Task<WorkspaceMemberOperationResult> UpdateWorkspaceAsync(
        Guid workspaceId,
        string actorUserId,
        string name,
        string? description);

    // Archiving never deletes anything: the workspace, its teams, projects
    // and boards stay as they are and simply stop appearing in normal lists.
    Task<WorkspaceMemberOperationResult> ArchiveWorkspaceAsync(
        Guid workspaceId,
        string actorUserId);

    Task<WorkspaceMemberOperationResult> UnarchiveWorkspaceAsync(
        Guid workspaceId,
        string actorUserId);

    // Archived workspaces the user is an active Owner or Admin of.
    Task<IReadOnlyList<ArchivedWorkspaceItem>> GetArchivedWorkspacesAsync(
        string userId);
}
