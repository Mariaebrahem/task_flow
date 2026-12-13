using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Teams;

/// <summary>
/// Who may edit, archive and restore a team.
///
///   Edit name / description    Workspace Owner or Admin, or the Team Lead
///   Archive / Unarchive        Workspace Owner or Admin
///
/// Either role may be null: a Workspace Admin is not necessarily a member
/// of the team, and a team member has no workspace management role.
/// </summary>
public static class TeamManagementRules
{
    public static bool CanEdit(WorkspaceRole? workspaceRole, TeamRole? teamRole)
        => (workspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin)
           || (workspaceRole != WorkspaceRole.Viewer &&
               teamRole == TeamRole.Lead);

    public static bool CanArchive(WorkspaceRole? workspaceRole)
        => workspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin;

    public static bool CanUnarchive(WorkspaceRole? workspaceRole)
        => workspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin;
}