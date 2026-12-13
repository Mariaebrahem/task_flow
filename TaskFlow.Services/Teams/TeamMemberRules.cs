using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Teams;

/// <summary>
/// Who may manage the people on a team.
///
///   Workspace Owner/Admin  add anyone, assign Lead/Member/Viewer
///   Team Lead              add people, assign Member/Viewer
///   everyone else          read only
///
/// A Team Lead cannot grant or change the Lead role, and cannot manage
/// another Lead. This keeps a Lead from locking out the workspace admins.
/// </summary>
public static class TeamMemberRules
{
    private static readonly TeamRole[] ManagerRoles =
    {
        TeamRole.Lead,
        TeamRole.Member,
        TeamRole.Viewer
    };

    private static readonly TeamRole[] LeadRoles =
    {
        TeamRole.Member,
        TeamRole.Viewer
    };

    public static bool CanManage(
        WorkspaceRole? workspaceRole,
        TeamRole? teamRole)
    {
        return workspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin
            || (workspaceRole != WorkspaceRole.Viewer &&
                teamRole == TeamRole.Lead);
    }

    public static IReadOnlyList<TeamRole> AssignableRoles(
        WorkspaceRole? workspaceRole,
        TeamRole? teamRole)
    {
        if (workspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin)
        {
            return ManagerRoles;
        }

        if (workspaceRole != WorkspaceRole.Viewer &&
            teamRole == TeamRole.Lead)
        {
            return LeadRoles;
        }

        return Array.Empty<TeamRole>();
    }

    public static bool CanAssign(
        WorkspaceRole? workspaceRole,
        TeamRole? teamRole,
        TeamRole role)
    {
        return AssignableRoles(workspaceRole, teamRole).Contains(role);
    }

    // A Lead can only touch members they are allowed to assign, so another
    // Lead is out of reach.
    public static bool CanManageMember(
        WorkspaceRole? workspaceRole,
        TeamRole? teamRole,
        TeamRole targetRole)
    {
        if (workspaceRole is WorkspaceRole.Owner or WorkspaceRole.Admin)
        {
            return true;
        }

        return workspaceRole != WorkspaceRole.Viewer &&
            teamRole == TeamRole.Lead &&
            targetRole != TeamRole.Lead;
    }
}
