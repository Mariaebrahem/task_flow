using TaskFlow.Data.Enums;
using TaskFlow.Services.Workspaces.Models;

namespace TaskFlow.Web.Models;

public sealed class WorkspaceDetailsViewModel
{
    public Guid Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public string? Description { get; init; }

    public WorkspaceRole CurrentUserRole { get; init; }

    public bool CanManageMembers { get; init; }


    // Decided from WorkspaceManagementRules; the service enforces them again.
    public bool CanEdit { get; init; }

    public bool CanArchive { get; init; }

    // The roles the current user may give to other people.
    public IReadOnlyList<WorkspaceRole> AssignableRoles { get; init; }
        = Array.Empty<WorkspaceRole>();

    public IReadOnlyList<WorkspaceMemberItem> Members { get; init; }
        = Array.Empty<WorkspaceMemberItem>();

    // Pending and expired invitations, shown only to managers.
    public IReadOnlyList<TaskFlow.Services.Invitations.Models.ResourceInvitationItem>
        PendingInvitations { get; init; }
        = Array.Empty<TaskFlow.Services.Invitations.Models.ResourceInvitationItem>();
}
