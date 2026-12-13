using TaskFlow.Data.Enums;
using TaskFlow.Services.Teams.Models;
using TaskFlow.Services.Workspaces.Models;

namespace TaskFlow.Services.Teams;

public interface ITeamService
{
    Task<IReadOnlyList<TeamListItem>> GetTeamsAsync(Guid workspaceId, string userId);

    // Active teams across several workspaces in one query, so a page can show
    // every team under every workspace without querying each workspace.
    Task<IReadOnlyList<TeamListItem>> GetTeamsForWorkspacesAsync(
        IReadOnlyCollection<Guid> workspaceIds,
        string userId);

    Task<TeamDetails?> GetTeamAsync(Guid teamId, Guid? expectedWorkspaceId, string userId);

    // Everyone on the team, including inactive members. Empty when the team
    // is not visible to the user.
    Task<IReadOnlyList<TeamMemberItem>> GetTeamMembersAsync(
        Guid teamId,
        string userId);

    // Add an existing TaskFlow account by email, or reactivate a former
    // member. Workspace Owner/Admin or Team Lead (TeamMemberRules).
    Task<WorkspaceMemberOperationResult> AddTeamMemberAsync(
        Guid teamId,
        string actorUserId,
        string email,
        TeamRole role);

    Task<WorkspaceMemberOperationResult> UpdateTeamMemberRoleAsync(
        Guid teamId,
        Guid membershipId,
        string actorUserId,
        TeamRole role);

    Task<WorkspaceMemberOperationResult> DeactivateTeamMemberAsync(
        Guid teamId,
        Guid membershipId,
        string actorUserId);

    Task<TeamCreationResult> CreateTeamAsync(
        Guid workspaceId,
        string userId,
        string name,
        string? description,
        bool isPrivate = false);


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
        string? description,
        bool isPrivate = false);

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
