using TaskFlow.Data.Enums;
using TaskFlow.Services.Projects.Models;
using TaskFlow.Services.Teams.Models;

namespace TaskFlow.Web.Models;

public sealed class TeamDetailsViewModel
{
    public Guid Id { get; init; }

    public Guid WorkspaceId { get; init; }

    public string WorkspaceName { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public bool IsPrivate { get; init; }

    public TeamRole? CurrentUserRole { get; init; }

    // Decided by TeamManagementRules in the service.
    public bool CanEdit { get; init; }

    public bool CanArchive { get; init; }

    // Whether the current user may add, re-role or deactivate team members.
    public bool CanManageMembers { get; init; }

    // Roles the current user is allowed to hand out (TeamMemberRules).
    public IReadOnlyList<TeamRole> AssignableRoles { get; init; }
        = Array.Empty<TeamRole>();

    // Everyone on the team, including inactive members.
    public IReadOnlyList<TeamMemberItem> Members { get; init; }
        = Array.Empty<TeamMemberItem>();

    // Pending and expired invitations, shown only to managers.
    public IReadOnlyList<TaskFlow.Services.Invitations.Models.ResourceInvitationItem>
        PendingInvitations { get; init; }
        = Array.Empty<TaskFlow.Services.Invitations.Models.ResourceInvitationItem>();

    // Projects in this team the current user can open.
    public IReadOnlyList<ProjectListItem> Projects { get; init; }
        = Array.Empty<ProjectListItem>();

    public int ActiveMemberCount => Members.Count(member => member.IsActive);
}
