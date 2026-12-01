using TaskFlow.Services.Teams.Models;
using TaskFlow.Services.Workspaces.Models;

namespace TaskFlow.Services.Teams;

public interface ITeamService
{
    Task<IReadOnlyList<TeamListItem>> GetTeamsAsync(Guid workspaceId, string userId);

    Task<TeamDetails?> GetTeamAsync(Guid teamId, Guid? expectedWorkspaceId, string userId);

    Task<TeamCreationResult> CreateTeamAsync(
        Guid workspaceId,
        string userId,
        string name,
        string? description);


    // What the user may do to this team, or null when the team is not
    // visible to them (unknown, archived, or no access).
    Task<TeamManagementAccess?> GetTeamManagementAccessAsync(
        Guid teamId,
        string userId);

    // Edit: Workspace Owner/Admin or the Team Lead (TeamManagementRules).
    Task<WorkspaceMemberOperationResult> UpdateTeamAsync(
        Guid teamId,
        string userId,
        string name,
        string? description);

    // Archive and restore: Workspace Owner/Admin. Nothing is deleted; the
    // team's projects stay as they are and are hidden with the team.
    Task<WorkspaceMemberOperationResult> ArchiveTeamAsync(
        Guid teamId,
        string userId);

    Task<WorkspaceMemberOperationResult> UnarchiveTeamAsync(
        Guid teamId,
        string userId);

    // Archived teams of a workspace; only Workspace Owner/Admin see them.
    Task<IReadOnlyList<ArchivedTeamItem>> GetArchivedTeamsAsync(
        Guid workspaceId,
        string userId);


}
