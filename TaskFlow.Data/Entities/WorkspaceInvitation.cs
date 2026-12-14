using TaskFlow.Data.Enums;

namespace TaskFlow.Data.Entities;

public class WorkspaceInvitation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    // The workspace the invitation ultimately belongs to. For Team and
    // Project invitations this is the parent workspace, which keeps the
    // hierarchy and the cascade behaviour intact.
    public Guid WorkspaceId { get; set; }

    // Which resource the invitation is for. ResourceId is the Workspace,
    // Team or Project id according to ResourceType. Existing rows created
    // before this field existed default to Workspace + WorkspaceId.
    public InvitationResourceType ResourceType { get; set; } = InvitationResourceType.Workspace;
    public Guid ResourceId { get; set; }

    public string InvitedEmail { get; set; } = string.Empty;

    // Resolved at invitation time from the authenticated inviter input.
    // Acceptance always compares this to the signed-in user; the client
    // never supplies a user id.
    public string? InvitedUserId { get; set; }

    // Workspace role. Kept for backwards compatibility with the original
    // workspace-only invitation table.
    public WorkspaceRole InvitedRole { get; set; } = WorkspaceRole.Member;

    // Team and Project invitations use their own typed roles.
    public TeamRole? InvitedTeamRole { get; set; }
    public ProjectRole? InvitedProjectRole { get; set; }

    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime? AcceptedAt { get; set; }
    public DateTime? DeclinedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime? RevokedAt { get; set; }
    public InvitationStatus Status { get; set; } = InvitationStatus.Pending;
    public string? InvitedByUserId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }

    public Workspace Workspace { get; set; } = null!;
    public ApplicationUser? InvitedUser { get; set; }
    public ApplicationUser? InvitedByUser { get; set; }
}
