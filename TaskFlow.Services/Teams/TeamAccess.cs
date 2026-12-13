using TaskFlow.Data.Entities;
using TaskFlow.Data.Enums;

namespace TaskFlow.Services.Teams;

/// <summary>
/// The single definition of who may open a team.
///
/// Standard teams are visible to every active member of their workspace.
/// Private teams are visible only to Workspace Owners/Admins and the team's
/// own active members. Archived teams and teams in archived workspaces are
/// never visible in normal lists.
/// </summary>
internal static class TeamAccess
{
    public static IQueryable<Team> ReadableBy(
        this IQueryable<Team> teams,
        string userId)
    {
        return teams.Where(team =>
            !team.IsArchived &&
            !team.Workspace.IsArchived &&
            (team.Workspace.Members.Any(member =>
                 member.UserId == userId &&
                 member.IsActive &&
                 (member.Role == WorkspaceRole.Owner ||
                  member.Role == WorkspaceRole.Admin)) ||
             (team.Workspace.Members.Any(member =>
                  member.UserId == userId &&
                  member.IsActive) &&
              team.Members.Any(member =>
                  member.UserId == userId &&
                  member.IsActive)) ||
             (!team.IsPrivate &&
              team.Workspace.Members.Any(member =>
                  member.UserId == userId &&
                  member.IsActive))));
    }
}
